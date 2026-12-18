import { test, expect } from "@playwright/test";
import {
  addPersianDays,
  formatAuditDetails,
  dayText,
  formatPersianDateTime,
  gregorianDay,
  monthLength,
  parsePersianDay,
  persianDateTimeUtc,
  persianDay,
  startOfPersianDayUtc,
} from "../src/persianDate";

test("Persian conversion round-trips Nowruz and leap Esfand without rollover", () => {
  const examples = [
    ["1399/12/30", "2021-03-20"],
    ["1400/01/01", "2021-03-21"],
    ["1403/01/01", "2024-03-20"],
    ["1403/12/30", "2025-03-20"],
    ["1404/01/01", "2025-03-21"],
    ["1405/01/01", "2026-03-21"],
  ];
  for (const [jalali, gregorian] of examples) {
    const parsed = parsePersianDay(jalali)!;
    expect(gregorianDay(parsed)!.toISOString().slice(0, 10)).toBe(gregorian);
    expect(dayText(persianDay(new Date(gregorian + "T00:00:00Z")))).toBe(
      jalali,
    );
  }
  expect(monthLength(1403, 12)).toBe(30);
  expect(monthLength(1404, 12)).toBe(29);
  expect(dayText(addPersianDays({ year: 1403, month: 12, day: 30 }, 1))).toBe(
    "1404/01/01",
  );
});
test("Persian and Arabic digits are accepted but invalid calendar dates are rejected", () => {
  expect(parsePersianDay("۱۴۰۵/۰۱/۰۱")).toEqual({
    year: 1405,
    month: 1,
    day: 1,
  });
  expect(parsePersianDay("١٤٠٥/٠١/٠١")).toEqual({
    year: 1405,
    month: 1,
    day: 1,
  });
  for (const input of [
    "1404/12/30",
    "1405/07/31",
    "1405/13/01",
    "1405/00/01",
    "1405/01/00",
    "2026-12-18T00:00",
    "-1/1/1",
  ])
    expect(parsePersianDay(input)).toBeNull();
});
test("search boundaries are Tehran midnight and the inclusive end advances one Persian day", () => {
  expect(startOfPersianDayUtc("۱۴۰۵/۰۹/۲۶")).toBe("2026-12-16T20:30:00.000Z");
  expect(startOfPersianDayUtc("۱۴۰۵/۰۹/۲۷", true)).toBe(
    "2026-12-18T20:30:00.000Z",
  );
  expect(startOfPersianDayUtc("1403/12/30", true)).toBe(
    "2025-03-20T20:30:00.000Z",
  );
});
test("historical Iranian DST is respected instead of assuming every day has 24 hours", () => {
  const from = startOfPersianDayUtc("1400/01/02")!;
  const until = startOfPersianDayUtc("1400/01/02", true)!;
  expect(from).toBe("2021-03-21T20:30:00.000Z");
  expect(until).toBe("2021-03-22T19:30:00.000Z");
  expect(new Date(until).getTime() - new Date(from).getTime()).toBe(
    23 * 3600000,
  );
  expect(persianDateTimeUtc("1400/01/02 00:30")).toBeNull();
});
test("security deadlines convert Persian Tehran time to Gregorian UTC", () => {
  expect(persianDateTimeUtc("۱۴۰۵/۰۱/۰۱ ۱۴:۳۰")).toBe(
    "2026-03-21T11:00:00.000Z",
  );
  expect(persianDateTimeUtc("1405/01/01 00:00")).toBe(
    "2026-03-20T20:30:00.000Z",
  );
  for (const invalid of [
    "1405/01/01 24:00",
    "1405/01/01 12:60",
    "1404/12/30 12:00",
    "1405/01/01",
  ])
    expect(persianDateTimeUtc(invalid)).toBeNull();
});
test("display explicitly uses the Persian calendar and Tehran across Gregorian midnight", () => {
  expect(formatPersianDateTime("2026-12-18T22:00:00Z")).toContain(
    "۲۸ آذر ۱۴۰۵",
  );
  expect(formatPersianDateTime("not-a-date")).toBe("تاریخ معتبر نیست");
});

test("audit date fields are displayed in Persian without mutating their stored JSON", () => {
  const original = JSON.stringify({
    UntilUtc: "2026-12-18T22:00:00",
    before: { TwoFactorSuspendedUntilUtc: "2026-12-18T22:00:00Z" },
    reason: "Synthetic",
  });
  const presented = JSON.parse(formatAuditDetails(original));
  expect(presented.UntilUtc).toContain("۲۸ آذر ۱۴۰۵");
  expect(presented.before.TwoFactorSuspendedUntilUtc).toBe(presented.UntilUtc);
  expect(JSON.parse(original).UntilUtc).toBe("2026-12-18T22:00:00");
  expect(formatAuditDetails("Legacy method string")).toBe(
    "Legacy method string",
  );
});
