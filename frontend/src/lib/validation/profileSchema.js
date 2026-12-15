import { z } from 'zod'

// Mirrors the backend's AddressDtoValidator (PROF-02) - UX only, the server
// copy (UpdateProfileRequestValidator.cs) is the one that actually matters.
const addressSchema = z.object({
  street: z.string().trim().min(1, 'Street is required.').max(200),
  city: z.string().trim().min(1, 'City is required.').max(100),
  state: z.string().trim().min(1, 'State is required.').max(100),
  postalCode: z.string().trim().min(1, 'Postal code is required.').max(20),
  country: z.string().trim().min(1, 'Country is required.').max(100),
})

const MIN_AGE = 18
const MAX_AGE = 120

function age(dateOfBirth) {
  const today = new Date()
  const dob = new Date(dateOfBirth)
  let years = today.getFullYear() - dob.getFullYear()
  const beforeBirthdayThisYear =
    today.getMonth() < dob.getMonth() ||
    (today.getMonth() === dob.getMonth() && today.getDate() < dob.getDate())
  if (beforeBirthdayThisYear) years--
  return years
}

// Mirrors UpdateProfileRequestValidator.cs (PROF-01..04).
export const profileSchema = z
  .object({
    fullName: z.string().trim().min(1, 'Full name is required.').max(200),
    mobileNumber: z
      .string()
      .trim()
      .regex(
        /^\+?[0-9]{10,15}$/,
        "Mobile number must be 10-15 digits, optionally starting with '+'.",
      ),
    dateOfBirth: z
      .string()
      .min(1, 'Date of birth is required.')
      .refine((dob) => new Date(dob) <= new Date(), 'Date of birth cannot be in the future.')
      .refine((dob) => age(dob) >= MIN_AGE, 'You must be at least 18 years old.')
      .refine((dob) => age(dob) <= MAX_AGE, 'Please check the date of birth.'),
    gender: z.enum(['Male', 'Female', 'Other', 'PreferNotToSay'], {
      message: 'Select a gender.',
    }),
    nationality: z.string().trim().min(1, 'Nationality is required.').max(100),
    currentAddress: addressSchema,
    addressSameAsCurrent: z.boolean(),
    permanentAddress: addressSchema.optional(),
    employmentType: z.enum(['Salaried', 'SelfEmployed', 'Student', 'Retired', 'Unemployed'], {
      message: 'Select an employment type.',
    }),
    employerName: z.string().trim().max(200).optional().or(z.literal('')),
    annualIncome: z.coerce.number().min(0, 'Annual income cannot be negative.'),
    govId: z
      .string()
      .trim()
      .regex(/^[A-Za-z]{5}[0-9]{4}[A-Za-z]{1}$/, 'Enter a valid PAN (5 letters, 4 digits, 1 letter - e.g. ABCDE1234F).')
      .optional()
      .or(z.literal('')),
  })
  .refine((data) => data.addressSameAsCurrent || Boolean(data.permanentAddress), {
    message: "Permanent address is required (or mark it as 'same as current address').",
    path: ['permanentAddress'],
  })
  .refine(
    (data) =>
      !['Salaried', 'SelfEmployed'].includes(data.employmentType) ||
      Boolean(data.employerName?.trim()),
    {
      message: 'Employer name is required for salaried/self-employed customers.',
      path: ['employerName'],
    },
  )

export const emptyAddress = { street: '', city: '', state: '', postalCode: '', country: '' }
