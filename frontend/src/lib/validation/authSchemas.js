import { z } from 'zod'

// AUTH-02's password policy, as one reusable schema instead of duplicated
// into every form that collects a new password - mirrors the backend's
// PasswordRules.cs extraction (Register + Reset Password both need this,
// previously only Register had it). This is UX only though - the server
// validator is the one that actually can't be bypassed.
const passwordSchema = z
  .string()
  .min(8, 'Password must be at least 8 characters.')
  .regex(/[A-Z]/, 'Password must contain at least one uppercase letter.')
  .regex(/[a-z]/, 'Password must contain at least one lowercase letter.')
  .regex(/[0-9]/, 'Password must contain at least one digit.')
  .regex(/[\W_]/, 'Password must contain at least one symbol.')

export const registerSchema = z
  .object({
    fullName: z.string().trim().min(1, 'Full name is required.').max(200),
    email: z.string().trim().email('Enter a valid email address.'),
    mobileNumber: z
      .string()
      .trim()
      .regex(
        /^\+?[0-9]{10,15}$/,
        "Mobile number must be 10-15 digits, optionally starting with '+'.",
      ),
    password: passwordSchema,
    confirmPassword: z.string(),
    acceptedTerms: z.boolean().refine((v) => v === true, {
      message: 'You must accept the Terms & Privacy policy to register.',
    }),
  })
  .refine((data) => data.password === data.confirmPassword, {
    message: 'Passwords do not match.',
    path: ['confirmPassword'],
  })

export const resetPasswordSchema = z
  .object({
    newPassword: passwordSchema,
    confirmPassword: z.string(),
  })
  .refine((data) => data.newPassword === data.confirmPassword, {
    message: 'Passwords do not match.',
    path: ['confirmPassword'],
  })
