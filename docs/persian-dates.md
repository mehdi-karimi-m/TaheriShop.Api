# Persian date input and display

Human-facing dates use the Persian (Solar Hijri) calendar and the business timezone **Asia/Tehran**. API instants and SQL values remain Gregorian UTC. This change does not convert or rewrite historical database values, and does not require an EF migration.

## Shared UI components

Use `src/web/TaheriShop.Panel/src/components/PersianDatePicker.tsx` for every date input. Set `withTime` for a date and a 24-hour time. Do not introduce native Gregorian `date`/`datetime-local` inputs or parse a Persian date with JavaScript's `Date` constructor. The component supports typed Persian, Arabic and Latin digits, slash or hyphen date separators, a Saturday-first RTL calendar, month/year navigation, today/clear controls, keyboard day navigation and Escape dismissal. Required and invalid dates use form constraint validation. Nonexistent Esfand dates are rejected rather than rolling into the next month.

All current input surfaces use this component:

- Customer and staff account statement filters.
- Per-user timed two-factor suspension.
- Global timed two-factor suspension.

The shared `date` formatter in `ui.tsx` delegates to `formatPersianDateTime` in `persianDate.ts`. It explicitly selects the Persian calendar, Persian digits and Tehran timezone for customer creation dates, account entries, audit timestamps and suspension status. Known UTC timestamp fields inside audit detail payloads are localized only for presentation; the stored audit payload remains unchanged.

## Conversion boundaries

`persianDate.ts` uses the browser's built-in `Intl` Persian calendar for both directions, so formatting and leap-year validation follow the same calendar. No additional library or remote service is required. Calendar navigation is supported for Persian years 1–9377, within the Gregorian four-digit storage range.

A date-only statement search is interpreted as Tehran civil days:

- Start: the actual beginning of the selected Tehran day, converted to UTC (`fromUtc`, inclusive).
- End: the actual beginning of the following Tehran day, converted to UTC (`untilUtc`, exclusive), so the selected end day is fully included.

The next day is a calendar operation, not an assumption that every local day lasts exactly 24 hours. Historical Iranian daylight-saving changes, including midnight jumps, are handled. For example, the Tehran day 1400/01/02 lasts 23 hours. A nonexistent local wall-clock time is rejected for a security deadline instead of silently shifting it.

Datetime input such as `1405/01/01 14:30` becomes `2026-03-21T11:00:00.000Z` before reaching the existing API. Filter input `1405/09/27` becomes start `2026-12-17T20:30:00.000Z` and exclusive end `2026-12-18T20:30:00.000Z`. Device locale/timezone does not change these values.

## Persistence and machine formats

SQL Server `datetime2` stores UTC coordinates but does not preserve CLR `DateTime.Kind`. The shared EF `UtcDateTimeConverter` restores `Utc` when reading DateTime properties, including nullable properties. UTC/unspecified stored coordinates remain unchanged; explicitly Local CLR values are converted to UTC when written. This ensures JSON responses carry `Z` instead of being interpreted as browser-local times. Existing APIs continue to validate UTC timestamps and query the stored Gregorian values.

Legacy migration must determine the meaning/timezone of legacy dates separately before importing them into the new application's UTC contract. This change does not reinterpret or import the legacy source database.

Machine-readable API timestamps, database values and sitemap ISO dates remain Gregorian. These are storage/interchange formats, not calendar controls or human-facing date labels. See the [Intl formatter reference](https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Intl/DateTimeFormat) for the explicit calendar/timezone options.

## Verification

Tests cover Nowruz and leap/non-leap Esfand, invalid input, Persian/Arabic digits, inclusive search boundaries, historical DST, datetime-to-UTC conversion, Persian display across UTC midnight, unchanged audit data, keyboard/month/year navigation, mobile layout, device timezone independence and persisted UTC metadata/JSON serialization.
