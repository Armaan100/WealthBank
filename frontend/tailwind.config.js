/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{js,jsx}'],
  theme: {
    extend: {
      colors: {
        // A navy + vivid-blue fintech palette (the look you asked for, in the
        // spirit of Razorpay's branding) - defined once here so every
        // component uses `bg-brand-600` etc. instead of hardcoded hex values.
        // Changing the brand later means editing this file only.
        brand: {
          50: '#eef4ff',
          100: '#dbe7ff',
          200: '#b8d0ff',
          300: '#8ab2ff',
          400: '#548dff',
          500: '#2e6bff', // primary accent - buttons, links, active states
          600: '#1a53e6',
          700: '#143fb3',
          800: '#102e82',
          900: '#0a2540', // deep navy - headers, footers, dark sections
          950: '#071a2e',
        },
      },
      fontFamily: {
        sans: [
          '"Plus Jakarta Sans"',
          'system-ui',
          '-apple-system',
          'Segoe UI',
          'Roboto',
          'sans-serif',
        ],
      },
    },
  },
  plugins: [],
}
