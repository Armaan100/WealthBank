import axiosInstance from './axiosInstance'

// PROF-01..06, PROF-08 - same thin-wrapper pattern as authService.
const profileService = {
  getProfile: () => axiosInstance.get('/profile'),
  updateProfile: (payload) => axiosInstance.put('/profile', payload),
  getOnboardingStatus: () => axiosInstance.get('/profile/onboarding-status'),
}

export default profileService
