import { useState } from 'react'

// A plain <input type="password"> with a show/hide toggle - used everywhere
// a password is typed (login, register, change/reset password) so people
// can check what they typed before submitting.
const PasswordInput = ({ id, name, value, onChange, required, autoComplete, className = '' }) => {
  const [visible, setVisible] = useState(false)

  return (
    <div className="relative">
      <input
        id={id}
        name={name}
        type={visible ? 'text' : 'password'}
        value={value}
        onChange={onChange}
        required={required}
        autoComplete={autoComplete}
        className={`w-full rounded-lg border border-gray-300 px-3 py-2 pr-10 text-sm shadow-sm focus:outline-none focus:ring-2 focus:ring-brand-300 ${className}`}
      />
      <button
        type="button"
        onClick={() => setVisible((v) => !v)}
        tabIndex={-1}
        aria-label={visible ? 'Hide password' : 'Show password'}
        className="absolute inset-y-0 right-0 flex items-center px-3 text-gray-400 hover:text-brand-700"
      >
        {visible ? (
          <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4">
            <path d="M3.28 2.22a.75.75 0 0 0-1.06 1.06l14.5 14.5a.75.75 0 1 0 1.06-1.06l-1.745-1.745a10.29 10.29 0 0 0 3.296-3.603.75.75 0 0 0 0-.744C17.812 6.678 14.52 4.5 10 4.5a9.98 9.98 0 0 0-4.31.965L3.28 2.22ZM7.53 6.47l1.59 1.59a2.5 2.5 0 0 1 3.32 3.32l1.59 1.59a4 4 0 0 0-6.5-6.5Z" />
            <path d="M3.228 7.47a10.3 10.3 0 0 0-1.969 2.782.75.75 0 0 0 0 .744C2.812 13.322 6.104 15.5 10 15.5c1.062 0 2.079-.162 3.03-.462l-1.278-1.278a4 4 0 0 1-4.983-4.983L4.985 6.993a10.4 10.4 0 0 0-1.757 1.478Z" />
          </svg>
        ) : (
          <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 20" fill="currentColor" className="h-4 w-4">
            <path d="M10 4.5c-4.52 0-7.812 2.178-9.646 5.457a.75.75 0 0 0 0 .744C2.188 13.822 5.48 16 10 16s7.812-2.178 9.646-5.457a.75.75 0 0 0 0-.744C17.812 6.678 14.52 4.5 10 4.5ZM10 13.5a3.5 3.5 0 1 1 0-7 3.5 3.5 0 0 1 0 7Z" />
          </svg>
        )}
      </button>
    </div>
  )
}

export default PasswordInput
