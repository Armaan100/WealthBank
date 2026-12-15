import { Outlet } from 'react-router-dom'
import Footer from './Footer'
import Navbar from './Navbar'

// The shared page shell (Navbar + Footer around whichever page is
// currently routed). <Outlet /> is react-router's slot for the matched
// child route - this is the .NET/React equivalent of a layout wrapping
// `children` in Express's view-rendering sense.
const Layout = () => {
  return (
    <div className="flex min-h-screen flex-col">
      <Navbar />
      <main className="flex-1">
        <Outlet />
      </main>
      <Footer />
    </div>
  )
}

export default Layout
