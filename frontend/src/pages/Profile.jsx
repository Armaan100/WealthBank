import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import profileService from '../api/profileService'
import { emptyAddress, profileSchema } from '../lib/validation/profileSchema'

// Maps the backend's RFC 7807 ValidationProblemDetails field names
// (PascalCase, matching UpdateProfileRequest's C# property names) to this
// form's field names. Nested address errors (e.g. "CurrentAddress.Street")
// aren't individually mapped - client-side validation already blocks those
// in the normal flow, so any that still get through the server validator
// render as a general form error instead of a dedicated field highlight.
const BACKEND_FIELD_MAP = {
  FullName: 'fullName',
  MobileNumber: 'mobileNumber',
  DateOfBirth: 'dateOfBirth',
  Gender: 'gender',
  Nationality: 'nationality',
  EmploymentType: 'employmentType',
  EmployerName: 'employerName',
  AnnualIncome: 'annualIncome',
  GovId: 'govId',
  '': 'form',
}

const EMPTY_FORM = {
  fullName: '',
  mobileNumber: '',
  dateOfBirth: '',
  gender: '',
  nationality: '',
  currentAddress: emptyAddress,
  permanentAddress: emptyAddress,
  addressSameAsCurrent: true,
  employmentType: '',
  employerName: '',
  annualIncome: '',
  govId: '',
}

const GENDERS = [
  { value: 'Male', label: 'Male' },
  { value: 'Female', label: 'Female' },
  { value: 'Other', label: 'Other' },
  { value: 'PreferNotToSay', label: 'Prefer not to say' },
]

const EMPLOYMENT_TYPES = [
  { value: 'Salaried', label: 'Salaried' },
  { value: 'SelfEmployed', label: 'Self-employed' },
  { value: 'Student', label: 'Student' },
  { value: 'Retired', label: 'Retired' },
  { value: 'Unemployed', label: 'Unemployed' },
]

const toFormAddress = (address) => (address ? { ...address } : emptyAddress)

// Converts the server's response shape (nullable sections, enum names as
// plain strings) into this form's always-defined shape.
const toFormState = (profile) => ({
  fullName: profile.fullName ?? '',
  mobileNumber: profile.mobileNumber ?? '',
  dateOfBirth: profile.dateOfBirth ?? '',
  gender: profile.gender ?? '',
  nationality: profile.nationality ?? '',
  currentAddress: toFormAddress(profile.currentAddress),
  permanentAddress: toFormAddress(profile.permanentAddress),
  addressSameAsCurrent: profile.addressSameAsCurrent ?? true,
  employmentType: profile.employmentType ?? '',
  employerName: profile.employerName ?? '',
  annualIncome: profile.annualIncome ?? '',
  govId: profile.govId ?? '',
})

const Profile = () => {
  const [form, setForm] = useState(EMPTY_FORM)
  const [email, setEmail] = useState('')
  const [completion, setCompletion] = useState(0)
  const [fieldErrors, setFieldErrors] = useState({})
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [saved, setSaved] = useState(false)

  useEffect(() => {
    const load = async () => {
      const { data } = await profileService.getProfile()
      setForm(toFormState(data))
      setEmail(data.email)
      setCompletion(data.completionPercentage)
      setLoading(false)
    }
    load()
  }, [])

  const handleChange = (e) => {
    const { name, value } = e.target
    setForm((prev) => ({ ...prev, [name]: value }))
  }

  const handleAddressChange = (section) => (e) => {
    const { name, value } = e.target
    setForm((prev) => ({ ...prev, [section]: { ...prev[section], [name]: value } }))
  }

  const handleSameAsCurrentChange = (e) => {
    setForm((prev) => ({ ...prev, addressSameAsCurrent: e.target.checked }))
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    setFieldErrors({})
    setSaved(false)

    const candidate = {
      ...form,
      permanentAddress: form.addressSameAsCurrent ? undefined : form.permanentAddress,
    }

    const result = profileSchema.safeParse(candidate)
    if (!result.success) {
      const errors = {}
      for (const issue of result.error.issues) {
        errors[issue.path[0]] = issue.message
      }
      setFieldErrors(errors)
      return
    }

    setSaving(true)
    try {
      const { data } = await profileService.updateProfile({
        fullName: form.fullName,
        mobileNumber: form.mobileNumber,
        dateOfBirth: form.dateOfBirth,
        gender: form.gender,
        nationality: form.nationality,
        currentAddress: form.currentAddress,
        permanentAddress: form.addressSameAsCurrent ? null : form.permanentAddress,
        addressSameAsCurrent: form.addressSameAsCurrent,
        employmentType: form.employmentType,
        employerName: form.employerName || null,
        annualIncome: Number(form.annualIncome),
        govId: form.govId || null,
      })
      setForm(toFormState(data))
      setCompletion(data.completionPercentage)
      setSaved(true)
    } catch (err) {
      const backendErrors = err.response?.data?.errors
      if (backendErrors) {
        const errors = {}
        for (const [field, messages] of Object.entries(backendErrors)) {
          const key = BACKEND_FIELD_MAP[field] ?? 'form'
          errors[key] = messages[0]
        }
        setFieldErrors(errors)
      } else {
        setFieldErrors({ form: 'Something went wrong. Please try again.' })
      }
    } finally {
      setSaving(false)
    }
  }

  if (loading) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Your profile</h1>
      <p className="mt-2 text-sm text-gray-600">{email} (verified email can&apos;t be changed here)</p>

      <CompletionBar percentage={completion} />

      <form onSubmit={handleSubmit} className="mt-8 space-y-10">
        {fieldErrors.form && (
          <p className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{fieldErrors.form}</p>
        )}

        <fieldset className="space-y-5">
          <legend className="text-sm font-semibold text-gray-900">Personal details</legend>
          <Field label="Full name" name="fullName" value={form.fullName} onChange={handleChange} error={fieldErrors.fullName} />
          <Field label="Mobile number" name="mobileNumber" value={form.mobileNumber} onChange={handleChange} error={fieldErrors.mobileNumber} />
          <Field label="Date of birth" name="dateOfBirth" type="date" value={form.dateOfBirth} onChange={handleChange} error={fieldErrors.dateOfBirth} />
          <SelectField label="Gender" name="gender" value={form.gender} onChange={handleChange} options={GENDERS} error={fieldErrors.gender} />
          <Field label="Nationality" name="nationality" value={form.nationality} onChange={handleChange} error={fieldErrors.nationality} />
        </fieldset>

        <fieldset className="space-y-5">
          <legend className="text-sm font-semibold text-gray-900">Current address</legend>
          <AddressFields address={form.currentAddress} onChange={handleAddressChange('currentAddress')} />
        </fieldset>

        <fieldset className="space-y-5">
          <legend className="text-sm font-semibold text-gray-900">Permanent address</legend>
          <label className="flex items-center gap-2 text-sm text-gray-700">
            <input
              type="checkbox"
              checked={form.addressSameAsCurrent}
              onChange={handleSameAsCurrentChange}
              className="h-4 w-4 rounded border-gray-300 text-brand-600 focus:ring-brand-500"
            />
            <span>Same as current address</span>
          </label>
          {!form.addressSameAsCurrent && (
            <AddressFields address={form.permanentAddress} onChange={handleAddressChange('permanentAddress')} />
          )}
          {fieldErrors.permanentAddress && (
            <p className="text-sm text-red-600">{fieldErrors.permanentAddress}</p>
          )}
        </fieldset>

        <fieldset className="space-y-5">
          <legend className="text-sm font-semibold text-gray-900">Employment &amp; financials</legend>
          <SelectField label="Employment type" name="employmentType" value={form.employmentType} onChange={handleChange} options={EMPLOYMENT_TYPES} error={fieldErrors.employmentType} />
          {['Salaried', 'SelfEmployed'].includes(form.employmentType) && (
            <Field label="Employer name" name="employerName" value={form.employerName} onChange={handleChange} error={fieldErrors.employerName} />
          )}
          <Field label="Annual income" name="annualIncome" type="number" value={form.annualIncome} onChange={handleChange} error={fieldErrors.annualIncome} />
        </fieldset>

        <fieldset className="space-y-5">
          <legend className="text-sm font-semibold text-gray-900">Government ID</legend>
          <Field
            label="PAN"
            name="govId"
            value={form.govId}
            onChange={handleChange}
            error={fieldErrors.govId}
            placeholder="ABCDE1234F"
          />
        </fieldset>

        {saved && (
          <div className="rounded-lg bg-green-50 px-3 py-2 text-sm text-green-700">
            <p>Profile saved.</p>
            {completion === 100 && (
              <p className="mt-1">
                Next: {' '}
                <Link to="/kyc" className="font-medium underline hover:text-green-800">
                  submit your KYC documents
                </Link>
                .
              </p>
            )}
          </div>
        )}

        <button
          type="submit"
          disabled={saving}
          className="w-full rounded-lg bg-brand-500 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-brand-600 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {saving ? 'Saving...' : 'Save profile'}
        </button>
      </form>
    </section>
  )
}

const CompletionBar = ({ percentage }) => (
  <div className="mt-6">
    <div className="flex items-center justify-between text-sm text-gray-600">
      <span>Profile completeness</span>
      <span className="font-semibold text-gray-900">{percentage}%</span>
    </div>
    <div className="mt-1 h-2 w-full rounded-full bg-gray-200">
      <div
        className="h-2 rounded-full bg-brand-500 transition-all"
        style={{ width: `${percentage}%` }}
      />
    </div>
  </div>
)

const AddressFields = ({ address, onChange }) => (
  <>
    <Field label="Street" name="street" value={address.street} onChange={onChange} />
    <Field label="City" name="city" value={address.city} onChange={onChange} />
    <Field label="State" name="state" value={address.state} onChange={onChange} />
    <Field label="Postal code" name="postalCode" value={address.postalCode} onChange={onChange} />
    <Field label="Country" name="country" value={address.country} onChange={onChange} />
  </>
)

const Field = ({ label, name, type = 'text', value, onChange, error, placeholder }) => (
  <div>
    <label htmlFor={name} className="block text-sm font-medium text-gray-700">
      {label}
    </label>
    <input
      id={name}
      name={name}
      type={type}
      value={value}
      onChange={onChange}
      placeholder={placeholder}
      className={`mt-1 w-full rounded-lg border px-3 py-2 text-sm shadow-sm focus:outline-none focus:ring-2 ${
        error ? 'border-red-400 focus:ring-red-300' : 'border-gray-300 focus:ring-brand-300'
      }`}
    />
    {error && <p className="mt-1 text-sm text-red-600">{error}</p>}
  </div>
)

const SelectField = ({ label, name, value, onChange, options, error }) => (
  <div>
    <label htmlFor={name} className="block text-sm font-medium text-gray-700">
      {label}
    </label>
    <select
      id={name}
      name={name}
      value={value}
      onChange={onChange}
      className={`mt-1 w-full rounded-lg border px-3 py-2 text-sm shadow-sm focus:outline-none focus:ring-2 ${
        error ? 'border-red-400 focus:ring-red-300' : 'border-gray-300 focus:ring-brand-300'
      }`}
    >
      <option value="">Select...</option>
      {options.map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </select>
    {error && <p className="mt-1 text-sm text-red-600">{error}</p>}
  </div>
)

export default Profile
