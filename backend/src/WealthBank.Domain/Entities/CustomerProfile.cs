namespace WealthBank.Domain.Entities;

/// <summary>
/// The business-facing profile for a registered customer. Deliberately
/// separate from the Identity/auth record (ApplicationUser, which lives in
/// Infrastructure - a framework detail Domain must never know about):
/// authentication data (password hash, lockout state, etc.) is Identity's
/// job, business data (who this person actually is) is this entity's job.
/// They're linked only by <see cref="UserId"/>.
///
/// Registration (AUTH-01/AUTH-02) only ever fills FullName/MobileNumber -
/// everything else here is filled in later via the Profile feature
/// (PROF-01..06, PROF-08). KYC fields (KycStatus, verified-document state,
/// etc.) still don't exist here - those are their own migration, added when
/// the KYC feature is built, not speculatively now.
/// </summary>
public sealed class CustomerProfile
{
    public Guid Id { get; private set; }

    /// <summary>The Identity user (ApplicationUser.Id) this profile belongs to.</summary>
    public Guid UserId { get; private set; }

    public string FullName { get; private set; }

    public string MobileNumber { get; private set; }

    public DateOnly? DateOfBirth { get; private set; }

    public Gender? Gender { get; private set; }

    public string? Nationality { get; private set; }

    /// <summary>PROF-02. Null until the customer fills in the Address section.</summary>
    public Address? CurrentAddress { get; private set; }

    /// <summary>
    /// PROF-02. When <see cref="AddressSameAsCurrent"/> is true this always
    /// mirrors <see cref="CurrentAddress"/> - enforced in
    /// <see cref="UpdateAddress"/>, the one place that sets either, so the
    /// two can never silently drift apart.
    /// </summary>
    public Address? PermanentAddress { get; private set; }

    public bool AddressSameAsCurrent { get; private set; }

    // Named "Employment", not "EmploymentType" - a property can't share its
    // own type's name without every later reference to the enum's members
    // (EmploymentType.Salaried, etc.) inside this class becoming ambiguous.
    public EmploymentType? Employment { get; private set; }

    /// <summary>PROF-03. Only meaningful for Salaried/SelfEmployed - required for those, ignored otherwise.</summary>
    public string? EmployerName { get; private set; }

    public decimal? AnnualIncome { get; private set; }

    /// <summary>
    /// PROF-04. The government ID, encrypted (ASP.NET Core Data Protection) -
    /// decryptable, unlike the password hash, because the owner must be able
    /// to see their own real value again on the edit screen.
    /// </summary>
    public string? GovIdCiphertext { get; private set; }

    /// <summary>
    /// PROF-08. A deterministic, keyed hash (HMAC, not plain SHA-256 - a gov
    /// ID has far less entropy than a 512-bit refresh token, so a keyed hash
    /// is what stops an offline guessing attack against a leaked column) of
    /// the normalized ID. Same input always hashes the same way, which is
    /// exactly what a uniqueness check and lookup need - Protect() alone
    /// can't do that, since Data Protection is deliberately non-deterministic.
    /// </summary>
    public string? GovIdHash { get; private set; }

    /// <summary>PROF-04. Precomputed "XXXXXX1234" form - lets any future screen show a masked ID without decrypting anything.</summary>
    public string? GovIdMasked { get; private set; }

    /// <summary>When the customer accepted Terms &amp; Privacy at registration (AUTH-01).</summary>
    public DateTime ConsentAcceptedAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? UpdatedAtUtc { get; private set; }

    /// <summary>
    /// KYC-08. Set when the current address changes after KYC was already
    /// Verified - the overall KYC status this becomes is computed in
    /// KycService (it needs to see the actual AddressProof document's
    /// status too, which this aggregate doesn't own), not stored here as
    /// its own enum.
    /// </summary>
    public bool AddressReverificationRequired { get; private set; }

    /// <summary>
    /// The one Officer/SubAdmin/Admin currently allowed to verify or reject
    /// this customer's KYC documents - null means the case is sitting in the
    /// open pool, unclaimed. Set either directly (an Admin/SubAdmin pushing
    /// the case to someone, including themself) or indirectly (an Admin/
    /// SubAdmin approving an Officer's KycAccessRequest for this case) - both
    /// paths go through <see cref="AssignKycOfficer"/>, so this is always
    /// the single source of truth for "who can act here right now."
    /// </summary>
    public Guid? AssignedKycOfficerUserId { get; private set; }

    public void AssignKycOfficer(Guid assigneeUserId, DateTime nowUtc)
    {
        AssignedKycOfficerUserId = assigneeUserId;
        UpdatedAtUtc = nowUtc;
    }

    // EF Core needs a parameterless constructor to materialize rows from the
    // database - private so application code can't accidentally create an
    // empty, invalid profile. Equivalent to Mongoose rebuilding a document
    // from a DB row without re-running your schema validators.
    private CustomerProfile()
    {
        FullName = string.Empty;
        MobileNumber = string.Empty;
    }

    private CustomerProfile(
        Guid id,
        Guid userId,
        string fullName,
        string mobileNumber,
        DateTime consentAcceptedAtUtc,
        DateTime createdAtUtc)
    {
        Id = id;
        UserId = userId;
        FullName = fullName;
        MobileNumber = mobileNumber;
        ConsentAcceptedAtUtc = consentAcceptedAtUtc;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>
    /// The only way to create a CustomerProfile. A named factory method
    /// (instead of a public constructor) reads as "register a new
    /// customer", not just "build an object", and it's the one place that
    /// can enforce invariants later (e.g. name/mobile format) without that
    /// logic leaking into the Application layer.
    /// </summary>
    public static CustomerProfile Register(
        Guid userId,
        string fullName,
        string mobileNumber,
        DateTime nowUtc)
    {
        return new CustomerProfile(
            id: Guid.NewGuid(),
            userId: userId,
            fullName: fullName,
            mobileNumber: mobileNumber,
            consentAcceptedAtUtc: nowUtc,
            createdAtUtc: nowUtc);
    }

    /// <summary>PROF-01. Email is deliberately not here - it's Identity's field, read-only once verified, never edited through the profile.</summary>
    public void UpdatePersonalDetails(
        string fullName,
        string mobileNumber,
        DateOnly dateOfBirth,
        Gender gender,
        string nationality,
        DateTime nowUtc)
    {
        FullName = fullName;
        MobileNumber = mobileNumber;
        DateOfBirth = dateOfBirth;
        Gender = gender;
        Nationality = nationality;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>PROF-02. sameAsCurrent collapses permanentAddress to currentAddress here, once, so no caller can store them out of sync.</summary>
    public void UpdateAddress(Address currentAddress, Address? permanentAddress, bool sameAsCurrent, DateTime nowUtc)
    {
        CurrentAddress = currentAddress;
        // A COPY, not the same reference as CurrentAddress - EF Core's
        // owned-type change tracker identifies instances by reference, so
        // one Address object assigned to two navigation properties on the
        // same entity gets logged as "the same entity tracked as two
        // different types" and its change tracking becomes unreliable.
        PermanentAddress = sameAsCurrent ? currentAddress with { } : permanentAddress;
        AddressSameAsCurrent = sameAsCurrent;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>PROF-03.</summary>
    public void UpdateEmployment(
        EmploymentType employmentType, string? employerName, decimal annualIncome, DateTime nowUtc)
    {
        Employment = employmentType;
        EmployerName = employerName;
        AnnualIncome = annualIncome;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// PROF-04/PROF-08. The uniqueness check against other customers'
    /// GovIdHash happens in the Application layer (ProfileService), which is
    /// the only place that can see every customer's profile at once - a
    /// single CustomerProfile aggregate can't enforce a rule about ALL other
    /// aggregates on its own.
    /// </summary>
    public void UpdateGovId(string ciphertext, string hash, string masked, DateTime nowUtc)
    {
        GovIdCiphertext = ciphertext;
        GovIdHash = hash;
        GovIdMasked = masked;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>KYC-08: a verified customer who changes their current address needs the address proof re-checked.</summary>
    public void FlagAddressReverificationRequired(DateTime nowUtc)
    {
        AddressReverificationRequired = true;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Called once the re-uploaded address proof is verified again.</summary>
    public void ClearAddressReverificationRequired(DateTime nowUtc)
    {
        AddressReverificationRequired = false;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// PROF-05. Four equally-weighted sections - Personal, Address,
    /// Employment, Government ID - each either fully done or not counted at
    /// all, so the percentage can't be fooled by filling in half a section.
    /// </summary>
    public int CompletionPercentage
    {
        get
        {
            var sectionsComplete = 0;
            if (IsPersonalComplete) sectionsComplete++;
            if (IsAddressComplete) sectionsComplete++;
            if (IsEmploymentComplete) sectionsComplete++;
            if (IsGovIdComplete) sectionsComplete++;
            return sectionsComplete * 25;
        }
    }

    /// <summary>PROF-05: "a profile must be 100% complete before any application can be submitted".</summary>
    public bool IsComplete => CompletionPercentage == 100;

    private bool IsPersonalComplete =>
        !string.IsNullOrWhiteSpace(FullName)
        && !string.IsNullOrWhiteSpace(MobileNumber)
        && DateOfBirth is not null
        && Gender is not null
        && !string.IsNullOrWhiteSpace(Nationality);

    private bool IsAddressComplete => CurrentAddress is not null && PermanentAddress is not null;

    private bool IsEmploymentComplete =>
        Employment is not null
        && AnnualIncome is not null
        && (Employment is not (EmploymentType.Salaried or EmploymentType.SelfEmployed)
            || !string.IsNullOrWhiteSpace(EmployerName));

    private bool IsGovIdComplete => !string.IsNullOrWhiteSpace(GovIdHash);
}
