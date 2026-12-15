import axiosInstance from './axiosInstance'

// Staff-only customer search, scoped server-side to what the caller has access to.
const customersService = {
  search: (q) => axiosInstance.get('/customers/search', { params: { q: q || undefined } }),
}

export default customersService
