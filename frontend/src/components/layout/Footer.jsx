// Computed once, at module load, not on every render - calling `new Date()`
// inside the component body would be an "impure" render (oxlint's
// react/purity rule correctly flags this).
const currentYear = new Date().getFullYear()

const Footer = () => {
  return (
    <footer className="bg-brand-900 text-brand-100">
      <div className="mx-auto max-w-6xl px-4 py-10 sm:px-6">
        <div className="flex flex-col items-start justify-between gap-6 sm:flex-row sm:items-center">
          <div className="flex items-center gap-2">
            <span className="flex h-8 w-8 items-center justify-center rounded-lg bg-white text-sm font-bold text-brand-900">
              W
            </span>
            <span className="text-lg font-semibold text-white">
              WealthBank
            </span>
          </div>
          <p className="text-sm text-brand-200">
            &copy; {currentYear} WealthBank. Built as a
            pre-joining assessment project.
          </p>
        </div>
      </div>
    </footer>
  )
}

export default Footer
