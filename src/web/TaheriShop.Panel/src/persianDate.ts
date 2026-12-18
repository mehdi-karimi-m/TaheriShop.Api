// UI calendar coordinates are Persian; transport/storage remain Gregorian UTC instants.
export const businessTimeZone = "Asia/Tehran";
export type PersianDay = { year: number; month: number; day: number };
const dayMs = 86_400_000;
export const persianMonths = [
  "فروردین",
  "اردیبهشت",
  "خرداد",
  "تیر",
  "مرداد",
  "شهریور",
  "مهر",
  "آبان",
  "آذر",
  "دی",
  "بهمن",
  "اسفند",
];
const calendar = new Intl.DateTimeFormat("en-u-ca-persian-nu-latn", {
  timeZone: "UTC",
  year: "numeric",
  month: "numeric",
  day: "numeric",
});
const wallClock = new Intl.DateTimeFormat("en-u-ca-gregory-nu-latn", {
  timeZone: businessTimeZone,
  year: "numeric",
  month: "numeric",
  day: "numeric",
  hour: "numeric",
  minute: "numeric",
  second: "numeric",
  hourCycle: "h23",
});
const display = new Intl.DateTimeFormat("fa-IR-u-ca-persian-nu-arabext", {
  timeZone: businessTimeZone,
  dateStyle: "medium",
  timeStyle: "short",
});
function parts(format: Intl.DateTimeFormat, date: Date) {
  return Object.fromEntries(
    format
      .formatToParts(date)
      .filter((p) => p.type !== "literal")
      .map((p) => [p.type, Number(p.value)]),
  );
}
export function asciiDigits(value: string) {
  return value.replace(/[۰-۹٠-٩]/g, (c) =>
    String(
      "۰۱۲۳۴۵۶۷۸۹".includes(c)
        ? "۰۱۲۳۴۵۶۷۸۹".indexOf(c)
        : "٠١٢٣٤٥٦٧٨٩".indexOf(c),
    ),
  );
}
export function persianDigits(value: string | number) {
  return String(value).replace(/[0-9]/g, (c) => "۰۱۲۳۴۵۶۷۸۹"[Number(c)]);
}
export function utcCivil(
  year: number,
  month: number,
  day: number,
  hour = 0,
  minute = 0,
  second = 0,
) {
  const date = new Date(0);
  date.setUTCFullYear(year, month - 1, day);
  date.setUTCHours(hour, minute, second, 0);
  return date;
}
export function persianDay(date: Date, timeZone = "UTC"): PersianDay {
  const p = parts(
    timeZone === "UTC"
      ? calendar
      : new Intl.DateTimeFormat("en-u-ca-persian-nu-latn", {
          timeZone,
          year: "numeric",
          month: "numeric",
          day: "numeric",
        }),
    date,
  );
  return { year: p.year, month: p.month, day: p.day };
}
function ordinal(p: PersianDay) {
  return p.year * 10000 + p.month * 100 + p.day;
}
export function gregorianDay(p: PersianDay): Date | null {
  if (
    !Number.isInteger(p.year) ||
    p.year < 1 ||
    p.year > 9377 ||
    !Number.isInteger(p.month) ||
    p.month < 1 ||
    p.month > 12 ||
    !Number.isInteger(p.day) ||
    p.day < 1 ||
    p.day > 31
  )
    return null;
  // Invert the browser's Persian calendar rather than mixing different leap-year algorithms.
  let low = Math.floor(utcCivil(p.year + 621, 1, 1).getTime() / dayMs);
  let high = Math.floor(utcCivil(p.year + 623, 1, 1).getTime() / dayMs);
  const target = ordinal(p);
  while (low < high) {
    const mid = Math.floor((low + high) / 2);
    if (ordinal(persianDay(new Date(mid * dayMs))) < target) low = mid + 1;
    else high = mid;
  }
  const result = new Date(low * dayMs);
  return ordinal(persianDay(result)) === target ? result : null;
}
export function dayText(p: PersianDay) {
  return `${String(p.year).padStart(4, "0")}/${String(p.month).padStart(2, "0")}/${String(p.day).padStart(2, "0")}`;
}
export function parsePersianDay(value: string): PersianDay | null {
  const match = /^(\d{1,4})[/-](\d{1,2})[/-](\d{1,2})$/.exec(
    asciiDigits(value.trim()),
  );
  if (!match) return null;
  const p = {
    year: Number(match[1]),
    month: Number(match[2]),
    day: Number(match[3]),
  };
  return gregorianDay(p) ? p : null;
}
export function monthLength(year: number, month: number) {
  return gregorianDay({ year, month, day: 31 })
    ? 31
    : gregorianDay({ year, month, day: 30 })
      ? 30
      : 29;
}
export function addPersianDays(p: PersianDay, count: number) {
  const g = gregorianDay(p);
  if (!g) throw new RangeError("Invalid Persian date");
  return persianDay(new Date(g.getTime() + count * dayMs));
}
export function startOfPersianDayUtc(
  value: string,
  nextDay = false,
): string | null {
  const p = parsePersianDay(value);
  if (!p) return null;
  const day = gregorianDay(p)!;
  const target = day.getTime() + (nextDay ? dayMs : 0);
  // Find the actual start of the Tehran day, including historical midnight DST jumps.
  let low = target - 2 * dayMs,
    high = target + 2 * dayMs;
  while (low < high) {
    const mid = Math.floor((low + high) / 2);
    const local = parts(wallClock, new Date(mid));
    const localDay = utcCivil(local.year, local.month, local.day).getTime();
    if (localDay < target) low = mid + 1;
    else high = mid;
  }
  return new Date(low).toISOString();
}
export function persianDateTimeUtc(value: string): string | null {
  const match = /^(\S+)\s+(\d{1,2}):(\d{2})$/.exec(asciiDigits(value.trim()));
  if (!match) return null;
  const p = parsePersianDay(match[1]);
  const hour = Number(match[2]),
    minute = Number(match[3]);
  if (!p || hour > 23 || minute > 59) return null;
  const civil = gregorianDay(p)!;
  civil.setUTCHours(hour, minute, 0, 0);
  const target = civil.getTime();
  let candidate = target;
  for (let i = 0; i < 4; i++) {
    const local = parts(wallClock, new Date(candidate));
    const offset =
      utcCivil(
        local.year,
        local.month,
        local.day,
        local.hour,
        local.minute,
        local.second,
      ).getTime() - candidate;
    candidate = target - offset;
  }
  const local = parts(wallClock, new Date(candidate));
  // Reject nonexistent local times instead of silently shifting a security deadline.
  if (
    utcCivil(
      local.year,
      local.month,
      local.day,
      local.hour,
      local.minute,
      local.second,
    ).getTime() !== target
  )
    return null;
  return new Date(candidate).toISOString();
}
export function formatPersianDateTime(value: string | null | undefined) {
  if (!value) return "تعیین نشده";
  const date = new Date(value);
  return Number.isFinite(date.getTime())
    ? `تاریخ ${display.format(date)}`
    : "تاریخ معتبر نیست";
}

// Audit payloads stay unchanged in storage; known UTC fields are localized for presentation.
export function formatAuditDetails(details: string) {
  try {
    return JSON.stringify(
      JSON.parse(details, (key, value: unknown) => {
        if (
          typeof value === "string" &&
          /(?:utc|occurredon|timestamp)$/i.test(key) &&
          /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(value)
        ) {
          return formatPersianDateTime(
            /(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : value + "Z",
          );
        }
        return value;
      }),
      null,
      2,
    );
  } catch {
    return details;
  }
}
