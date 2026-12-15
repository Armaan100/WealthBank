namespace WealthBank.Domain.Entities;

/// <summary>
/// APP-01..09/DOC-01..03. One customer's application for one product.
/// Named "ProductApplication", not "Application" - this project's own
/// Application LAYER (WealthBank.Application) already owns that name, and
/// ASP.NET's own hosting types live under a similar name too.
///
/// §5.1's state machine is enforced ONLY here, via the named transition
/// methods below - never by a caller setting <see cref="Status"/> directly
/// (there is no public setter). An invalid transition throws
/// <see cref="InvalidOperationException"/>, which the Application layer
/// turns into HTTP 409 Conflict, matching the requirements doc's own words.
/// </summary>
public sealed class ProductApplication
{
    public Guid Id { get; private set; }

    /// <summary>APP-06. Null until Submit() assigns one - a Draft has no reference number yet.</summary>
    public string? ReferenceNumber { get; private set; }

    public Guid CustomerUserId { get; private set; }

    public string ProductCode { get; private set; }

    public ApplicationStatus Status { get; private set; }

    /// <summary>The wizard's product-specific fields (amount, tenure, ...), serialized JSON - APP-03's "Product details" step. Editable only while Draft.</summary>
    public string? ExtraFieldsJson { get; private set; }

    /// <summary>APP-05: the profile data as it existed AT SUBMIT TIME, frozen. Null until Submit().</summary>
    public string? ProfileSnapshotJson { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public DateTime? SubmittedAtUtc { get; private set; }

    /// <summary>BO-01's "assigned to me" filter and BO-02's "picks up (assigns to self)". Null until an officer picks this up.</summary>
    public Guid? AssignedOfficerUserId { get; private set; }

    /// <summary>BO-06. Null unless Status is Rejected.</summary>
    public ApplicationRejectionReasonCode? RejectionReasonCode { get; private set; }

    /// <summary>NOTIF (§7 "SLA breach"): set the first time the periodic scan notifies officers about this application, so it's never sent twice for the same breach.</summary>
    public DateTime? SlaBreachNotifiedAtUtc { get; private set; }

    /// <summary>NOTIF (§7 "Draft expiring in 3 days"): same idempotency purpose as <see cref="SlaBreachNotifiedAtUtc"/>.</summary>
    public DateTime? DraftExpiryWarnedAtUtc { get; private set; }

    private readonly List<ApplicationStatusHistoryEntry> history = [];

    public IReadOnlyList<ApplicationStatusHistoryEntry> History => history.AsReadOnly();

    private ProductApplication()
    {
        ProductCode = string.Empty;
    }

    private ProductApplication(Guid id, Guid customerUserId, string productCode, DateTime nowUtc)
    {
        Id = id;
        CustomerUserId = customerUserId;
        ProductCode = productCode;
        Status = ApplicationStatus.Draft;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
        history.Add(new ApplicationStatusHistoryEntry(id, null, ApplicationStatus.Draft, customerUserId, nowUtc, "Application started.", null));
    }

    /// <summary>APP-07's "one active application per product" is checked by the caller (it needs to see every OTHER application for this customer+product, which a single aggregate can't) before this is ever called.</summary>
    public static ProductApplication StartDraft(Guid customerUserId, string productCode, DateTime nowUtc) =>
        new(Guid.NewGuid(), customerUserId, productCode, nowUtc);

    /// <summary>APP-04: autosave. Only while Draft - once submitted, the wizard's inputs are frozen into ProfileSnapshotJson/ExtraFieldsJson together.</summary>
    public void SaveDraft(string extraFieldsJson, DateTime nowUtc)
    {
        EnsureStatus(ApplicationStatus.Draft, "save a draft");
        ExtraFieldsJson = extraFieldsJson;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>APP-04: drafts untouched for 30 days expire. Computed lazily on read (the same "derive, don't run a background job yet" approach KYC used for its own status) rather than a scheduled worker.</summary>
    public bool IsStaleDraft(DateTime nowUtc) => Status == ApplicationStatus.Draft && nowUtc - UpdatedAtUtc > TimeSpan.FromDays(30);

    public void Expire(DateTime nowUtc)
    {
        EnsureStatus(ApplicationStatus.Draft, "expire");
        Transition(ApplicationStatus.Expired, actorUserId: null, nowUtc, "This draft expired after 30 days of inactivity.", null);
    }

    /// <summary>True for a Draft between 27 and 30 days old that hasn't been warned about yet - the 3-day window before Expire() would apply.</summary>
    public bool NeedsDraftExpiryWarning(DateTime nowUtc) =>
        Status == ApplicationStatus.Draft
        && DraftExpiryWarnedAtUtc is null
        && nowUtc - UpdatedAtUtc > TimeSpan.FromDays(27);

    public void MarkDraftExpiryWarned(DateTime nowUtc) => DraftExpiryWarnedAtUtc = nowUtc;

    /// <summary>BO-07: true the first time an officer-pending application crosses 48h without having been flagged yet.</summary>
    public bool NeedsSlaBreachNotification(DateTime nowUtc) =>
        Status is ApplicationStatus.Submitted or ApplicationStatus.UnderReview
        && SlaBreachNotifiedAtUtc is null
        && nowUtc - UpdatedAtUtc > TimeSpan.FromHours(48);

    public void MarkSlaBreachNotified(DateTime nowUtc) => SlaBreachNotifiedAtUtc = nowUtc;

    /// <summary>APP-05/APP-06: freezes the profile snapshot and assigns the human-readable reference number. The caller has already checked profile completeness, KYC >= Submitted, and mandatory product documents.</summary>
    public void Submit(string referenceNumber, string profileSnapshotJson, string extraFieldsJson, DateTime nowUtc)
    {
        EnsureStatus(ApplicationStatus.Draft, "submit");
        ReferenceNumber = referenceNumber;
        ProfileSnapshotJson = profileSnapshotJson;
        ExtraFieldsJson = extraFieldsJson;
        SubmittedAtUtc = nowUtc;
        Transition(ApplicationStatus.Submitted, CustomerUserId, nowUtc, "Application submitted.", null);
    }

    /// <summary>APP-08.</summary>
    public void Withdraw(Guid actorUserId, DateTime nowUtc)
    {
        if (Status is not (ApplicationStatus.Submitted or ApplicationStatus.UnderReview or ApplicationStatus.DocumentsRequired))
        {
            throw new InvalidOperationException($"Cannot withdraw an application in status {Status}.");
        }

        Transition(ApplicationStatus.Withdrawn, actorUserId, nowUtc, "Application withdrawn by customer.", null);
    }

    /// <summary>
    /// BO-02, re-worked into the same push/pull case-assignment system KYC uses: an Admin/SubAdmin
    /// pushes this to an Officer/SubAdmin (or themself), or an Officer's access request gets approved.
    /// Assigning a still-open application also starts its review (Submitted -> UnderReview); re-assigning
    /// one already under review just transfers ownership without disturbing its status.
    /// </summary>
    public void AssignOfficer(Guid assigneeUserId, DateTime nowUtc)
    {
        if (Status is not (ApplicationStatus.Submitted or ApplicationStatus.UnderReview or ApplicationStatus.DocumentsRequired))
        {
            throw new InvalidOperationException($"Cannot assign an officer to an application in status {Status}.");
        }

        AssignedOfficerUserId = assigneeUserId;
        if (Status == ApplicationStatus.Submitted)
        {
            Transition(ApplicationStatus.UnderReview, assigneeUserId, nowUtc, "Your application is now under review.", null);
        }
        else
        {
            UpdatedAtUtc = nowUtc;
        }
    }

    /// <summary>BO-05.</summary>
    public void RequestDocuments(Guid officerUserId, string customerVisibleComment, DateTime nowUtc)
    {
        EnsureStatus(ApplicationStatus.UnderReview, "request documents for");
        Transition(ApplicationStatus.DocumentsRequired, officerUserId, nowUtc, customerVisibleComment, null);
    }

    /// <summary>§5.1: DocumentsRequired --> UnderReview once the customer re-uploads and resubmits.</summary>
    public void ResubmitAfterDocuments(Guid actorUserId, DateTime nowUtc)
    {
        EnsureStatus(ApplicationStatus.DocumentsRequired, "resubmit");
        Transition(ApplicationStatus.UnderReview, actorUserId, nowUtc, "Documents resubmitted - back under review.", null);
    }

    /// <summary>BO-06. The caller has already checked KYC Verified + all product documents Verified.</summary>
    public void Approve(Guid officerUserId, DateTime nowUtc)
    {
        EnsureStatus(ApplicationStatus.UnderReview, "approve");
        Transition(ApplicationStatus.Approved, officerUserId, nowUtc, "Application approved.", null);
    }

    /// <summary>BO-06.</summary>
    public void Reject(Guid officerUserId, ApplicationRejectionReasonCode reasonCode, string? internalNote, DateTime nowUtc)
    {
        EnsureStatus(ApplicationStatus.UnderReview, "reject");
        RejectionReasonCode = reasonCode;
        Transition(ApplicationStatus.Rejected, officerUserId, nowUtc, GetCustomerFacingRejectionReason(reasonCode), internalNote);
    }

    /// <summary>TRK-04: "a customer-friendly reason CATEGORY" - never the internal note, and never anything more specific than this fixed, pre-approved wording.</summary>
    public static string GetCustomerFacingRejectionReason(ApplicationRejectionReasonCode reasonCode) => reasonCode switch
    {
        ApplicationRejectionReasonCode.EligibilityNotMet => "Eligibility criteria not met.",
        ApplicationRejectionReasonCode.IncompleteDocumentation => "Documentation provided was incomplete.",
        ApplicationRejectionReasonCode.DuplicateApplication => "A duplicate application already exists.",
        ApplicationRejectionReasonCode.FraudSuspected => "We were unable to verify this application.",
        _ => "Your application was not approved.",
    };

    private void EnsureStatus(ApplicationStatus required, string action)
    {
        if (Status != required)
        {
            throw new InvalidOperationException($"Cannot {action} an application in status {Status}.");
        }
    }

    private void Transition(ApplicationStatus to, Guid? actorUserId, DateTime nowUtc, string? customerVisibleComment, string? internalNote)
    {
        history.Add(new ApplicationStatusHistoryEntry(Id, Status, to, actorUserId, nowUtc, customerVisibleComment, internalNote));
        Status = to;
        UpdatedAtUtc = nowUtc;
    }
}
