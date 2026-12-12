const rawBaseUrl = import.meta.env.VITE_API_BASE_URL || 'http://localhost:8080';
export const API_BASE_URL = rawBaseUrl.replace(/\/+$/, '');

export class ApiError extends Error {
  constructor(message, status = 0) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
  }
}

async function request(path, options = {}) {
  const url = `${API_BASE_URL}${path}`;
  const headers = {
    Accept: 'application/json',
    ...(options.headers || {}),
  };

  if (options.body !== undefined && !headers['Content-Type']) {
    headers['Content-Type'] = 'application/json';
  }

  let response;
  try {
    response = await fetch(url, {
      ...options,
      headers,
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
    });
  } catch {
    throw new ApiError(
      `Cannot connect to the backend server (${API_BASE_URL}). Please check that the server is running and try again.`,
      0
    );
  }

  const contentType = response.headers.get('content-type') || '';
  let data = null;
  if (contentType.includes('application/json')) {
    try {
      data = await response.json();
    } catch {
      data = null;
    }
  } else {
    const text = await response.text();
    if (text) {
      try {
        data = JSON.parse(text);
      } catch {
        data = { message: text };
      }
    }
  }

  if (!response.ok) {
    const serverMessage = data?.error || data?.title || data?.message;
    const fallback = getFallbackErrorMessage(response.status);
    throw new ApiError(serverMessage || fallback, response.status);
  }

  return data;
}

function getFallbackErrorMessage(status) {
  if (status === 400) return 'Invalid input. Please check the form fields and try again.';
  if (status === 404) return 'The requested record was not found.';
  if (status === 409) return 'This action conflicts with existing data (it may have already been completed).';
  if (status === 422) return 'The request could not be processed due to business rules.';
  if (status >= 500) return 'The server encountered an unexpected error. Please try again.';
  return `Request failed with status ${status}.`;
}

export const api = {
  getHealth: () => request('/health'),

  getBranches: () => request('/branches'),
  createBranch: (payload) => request('/branches', { method: 'POST', body: payload }),

  getPrograms: () => request('/programs'),
  createProgram: (payload) => request('/programs', { method: 'POST', body: payload }),
  updateCourseFee: (courseId, fee) =>
    request(`/courses/${courseId}`, { method: 'PATCH', body: { fee } }),

  getStudents: (search = '') => {
    const trimmed = search.trim();
    const qs = trimmed ? `?search=${encodeURIComponent(trimmed)}` : '';
    return request(`/students${qs}`);
  },
  enrollStudent: (payload) => request('/students', { method: 'POST', body: payload }),
  getStudentDetails: (studentId) => request(`/students/${studentId}`),

  takePayment: (studentId, payload, idempotencyKey) =>
    request(`/students/${studentId}/payments`, {
      method: 'POST',
      body: payload,
      headers: idempotencyKey ? { 'Idempotency-Key': idempotencyKey } : {},
    }),

  reversePayment: (paymentId, reason, idempotencyKey) =>
    request(`/payments/${paymentId}/reversal`, {
      method: 'POST',
      body: { reason },
      headers: idempotencyKey ? { 'Idempotency-Key': idempotencyKey } : {},
    }),

  getDailyCollection: (branchId, date) => {
    const qs = date ? `?date=${encodeURIComponent(date)}` : '';
    return request(`/branches/${branchId}/collections${qs}`);
  },

  getBranchDueReport: (branchId) => request(`/branches/${branchId}/due-report`),
};
