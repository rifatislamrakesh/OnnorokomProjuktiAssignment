export const BD_TIMEZONE = 'Asia/Dhaka';

const bdDateTimeFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: BD_TIMEZONE,
  year: 'numeric',
  month: 'short',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hour12: true,
});

const bdDateFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: BD_TIMEZONE,
  year: 'numeric',
  month: 'short',
  day: '2-digit',
});

const bdIsoDateFormatter = new Intl.DateTimeFormat('en-CA', {
  timeZone: BD_TIMEZONE,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
});

const bdDateTimePartsFormatter = new Intl.DateTimeFormat('en-CA', {
  timeZone: BD_TIMEZONE,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  hour12: false,
});

export function formatBdDateTime(isoValue) {
  if (!isoValue) return '-';
  const date = new Date(isoValue);
  if (Number.isNaN(date.getTime())) return String(isoValue);
  return bdDateTimeFormatter.format(date);
}

export function formatBdDate(isoValue) {
  if (!isoValue) return '-';
  const date = new Date(isoValue);
  if (Number.isNaN(date.getTime())) return String(isoValue);
  return bdDateFormatter.format(date);
}

// Always returns today's YYYY-MM-DD in Asia/Dhaka regardless of browser timezone.
export function getTodayBdDate() {
  return bdIsoDateFormatter.format(new Date());
}

// Returns current Asia/Dhaka datetime formatted for <input type="datetime-local">.
export function getNowBdDateTimeLocal() {
  const parts = bdDateTimePartsFormatter.formatToParts(new Date());
  const map = Object.fromEntries(parts.map((p) => [p.type, p.value]));
  const hour = map.hour === '24' ? '00' : map.hour;
  return `${map.year}-${map.month}-${map.day}T${hour}:${map.minute}`;
}

// Converts a datetime-local string (interpreted as Asia/Dhaka) into explicit +06:00 ISO-8601.
export function bdLocalInputToIso(rawValue) {
  if (!rawValue || !rawValue.trim()) return null;
  const trimmed = rawValue.trim();
  // YYYY-MM-DDTHH:mm -> YYYY-MM-DDTHH:mm:00+06:00
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(trimmed)) {
    return `${trimmed}:00+06:00`;
  }
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}$/.test(trimmed)) {
    return `${trimmed}+06:00`;
  }
  return trimmed;
}

export function formatTaka(amount) {
  const num = Number(amount ?? 0);
  if (Number.isNaN(num)) return '0 BDT';
  return `${num.toLocaleString('en-BD')} BDT`;
}

// Matches backend MoneyHelper.CalculateDiscount: exact .5 rounds up.
export function calculateDiscountPreview(totalFee, discountPercent) {
  const fee = Number(totalFee) || 0;
  const pct = Number(discountPercent);
  if (fee <= 0 || Number.isNaN(pct) || pct <= 0) {
    return { discountAmount: 0, totalPayable: fee };
  }
  // Multiply in scaled integer space (pct has at most 2 decimals -> x100) to avoid float drift.
  const scaledPct = Math.round(pct * 100);
  const numerator = fee * scaledPct;
  const discountAmount = Math.floor((numerator + 5000) / 10000);
  return {
    discountAmount,
    totalPayable: Math.max(0, fee - discountAmount),
  };
}

export function generateIdempotencyKey() {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `idem-${Date.now()}-${Math.random().toString(36).slice(2, 11)}`;
}
