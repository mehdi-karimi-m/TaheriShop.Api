import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { CalendarDays, ChevronLeft, ChevronRight, X } from "lucide-react";
import {
  addPersianDays,
  asciiDigits,
  businessTimeZone,
  dayText,
  gregorianDay,
  monthLength,
  parsePersianDay,
  persianDateTimeUtc,
  persianDay,
  persianDigits,
  persianMonths,
} from "../persianDate";

type Props = {
  label: string;
  value: string;
  onChange: (value: string) => void;
  withTime?: boolean;
  required?: boolean;
  disabled?: boolean;
};
export function PersianDatePicker({
  label,
  value,
  onChange,
  withTime = false,
  required = false,
  disabled = false,
}: Props) {
  const id = useId();
  const root = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const grid = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const [focusRevision, setFocusRevision] = useState(0);
  const selected = parsePersianDay(
    asciiDigits(value).trim().split(/\s+/)[0] ?? "",
  );
  const today = persianDay(new Date(), businessTimeZone);
  const [cursor, setCursor] = useState(selected ?? today);
  const valid =
    !value ||
    (withTime ? !!persianDateTimeUtc(value) : !!parsePersianDay(value));
  const time = asciiDigits(value).trim().split(/\s+/)[1] ?? "00:00";
  const length = monthLength(cursor.year, cursor.month);
  const start = gregorianDay({
    year: cursor.year,
    month: cursor.month,
    day: 1,
  })!;
  const offset = (start.getUTCDay() + 1) % 7;
  useEffect(() => {
    input.current?.setCustomValidity(
      valid
        ? ""
        : withTime
          ? "تاریخ و ساعت شمسی معتبر وارد کنید؛ نمونه ۱۴۰۵/۰۹/۲۸ ۱۴:۳۰"
          : "تاریخ شمسی معتبر وارد کنید؛ نمونه ۱۴۰۵/۰۹/۲۸",
    );
  }, [valid, withTime]);
  useEffect(() => {
    if (!open) return;
    grid.current?.querySelector<HTMLButtonElement>('[tabindex="0"]')?.focus();
  }, [open, focusRevision]);
  useEffect(() => {
    if (!open) return;
    function outside(event: PointerEvent) {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    }
    document.addEventListener("pointerdown", outside);
    return () => document.removeEventListener("pointerdown", outside);
  }, [open]);
  function close() {
    setOpen(false);
    trigger.current?.focus();
  }
  function choose(day: number) {
    setCursor({ ...cursor, day });
    onChange(dayText({ ...cursor, day }) + (withTime ? ` ${time}` : ""));
    if (!withTime) close();
  }
  function changeMonth(delta: number) {
    const index = cursor.year * 12 + cursor.month - 1 + delta;
    const year = Math.floor(index / 12),
      month = (index % 12) + 1;
    if (year < 1 || year > 9377) return;
    setCursor({
      year,
      month,
      day: Math.min(cursor.day, monthLength(year, month)),
    });
  }
  function keyboard(event: KeyboardEvent<HTMLDivElement>) {
    if (
      [
        "ArrowLeft",
        "ArrowRight",
        "ArrowDown",
        "ArrowUp",
        "Home",
        "End",
        "PageUp",
        "PageDown",
      ].includes(event.key)
    )
      setFocusRevision((revision) => revision + 1);
    const delta = (
      { ArrowLeft: 1, ArrowRight: -1, ArrowDown: 7, ArrowUp: -7 } as Record<
        string,
        number
      >
    )[event.key];
    if (delta !== undefined) {
      event.preventDefault();
      const next = addPersianDays(cursor, delta);
      if (next.year >= 1 && next.year <= 9377) setCursor(next);
    } else if (event.key === "PageUp" || event.key === "PageDown") {
      event.preventDefault();
      changeMonth(event.key === "PageUp" ? -1 : 1);
    } else if (event.key === "Home" || event.key === "End") {
      event.preventDefault();
      const weekday = (gregorianDay(cursor)!.getUTCDay() + 1) % 7;
      const next = addPersianDays(
        cursor,
        event.key === "Home" ? -weekday : 6 - weekday,
      );
      if (next.year >= 1 && next.year <= 9377) setCursor(next);
    }
  }
  return (
    <div
      className="field persian-date-field"
      ref={root}
      onBlur={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget as Node))
          setOpen(false);
      }}
      onKeyDown={(event) => {
        if (event.key === "Escape" && open) {
          event.preventDefault();
          event.stopPropagation();
          close();
        }
      }}
    >
      <label htmlFor={id}>
        {label}
        {required && <em aria-hidden="true"> *</em>}
      </label>
      <div className="persian-date-input">
        <input
          ref={input}
          id={id}
          aria-label={label}
          type="text"
          dir="ltr"
          value={persianDigits(value)}
          onChange={(event) => onChange(asciiDigits(event.target.value))}
          required={required}
          disabled={disabled}
          maxLength={withTime ? 21 : 10}
          autoComplete="off"
          placeholder={withTime ? "۱۴۰۵/۰۹/۲۸ ۱۴:۳۰" : "۱۴۰۵/۰۹/۲۸"}
          aria-describedby={`${id}-hint`}
          aria-haspopup="dialog"
          aria-expanded={open}
          aria-controls={open ? `${id}-calendar` : undefined}
        />
        <button
          ref={trigger}
          className="icon-button"
          type="button"
          disabled={disabled}
          aria-label={`باز کردن تقویم ${label}`}
          aria-haspopup="dialog"
          aria-expanded={open}
          onClick={() => {
            if (!open) setCursor(selected ?? today);
            setOpen(!open);
          }}
        >
          <CalendarDays size={20} />
        </button>
      </div>
      <small id={`${id}-hint`}>
        {withTime
          ? "تاریخ شمسی و ساعت ۲۴ساعته به وقت تهران"
          : "تاریخ شمسی؛ مبنای بازه، وقت تهران است."}
      </small>
      {open && (
        <div
          id={`${id}-calendar`}
          className="persian-calendar"
          role="dialog"
          aria-label={`تقویم شمسی ${label}`}
        >
          <div className="calendar-heading">
            <strong>تقویم شمسی</strong>
            <button
              className="icon-button"
              type="button"
              aria-label="بستن تقویم"
              onClick={close}
            >
              <X size={18} />
            </button>
          </div>
          <div className="calendar-controls">
            <button
              className="icon-button"
              type="button"
              aria-label="ماه قبل"
              disabled={cursor.year === 1 && cursor.month === 1}
              onClick={() => changeMonth(-1)}
            >
              <ChevronRight size={18} />
            </button>
            <select
              aria-label="ماه شمسی"
              value={cursor.month}
              onChange={(e) => {
                const month = Number(e.target.value);
                setCursor({
                  ...cursor,
                  month,
                  day: Math.min(cursor.day, monthLength(cursor.year, month)),
                });
              }}
            >
              {persianMonths.map((month, i) => (
                <option value={i + 1} key={month}>
                  {month}
                </option>
              ))}
            </select>
            <input
              aria-label="سال شمسی"
              inputMode="numeric"
              value={persianDigits(cursor.year)}
              onChange={(e) => {
                const year = Number(asciiDigits(e.target.value));
                if (Number.isInteger(year) && year >= 1 && year <= 9377)
                  setCursor({
                    ...cursor,
                    year,
                    day: Math.min(cursor.day, monthLength(year, cursor.month)),
                  });
              }}
            />
            <button
              className="icon-button"
              type="button"
              aria-label="ماه بعد"
              disabled={cursor.year === 9377 && cursor.month === 12}
              onClick={() => changeMonth(1)}
            >
              <ChevronLeft size={18} />
            </button>
          </div>
          <p className="calendar-month" aria-live="polite">
            ماه {persianMonths[cursor.month - 1]} {persianDigits(cursor.year)}
          </p>
          <div className="calendar-weekdays" aria-hidden="true">
            {["ش", "ی", "د", "س", "چ", "پ", "ج"].map((d, i) => (
              <span key={i}>{d}</span>
            ))}
          </div>
          <div
            className="calendar-days"
            ref={grid}
            role="grid"
            aria-label="روزهای ماه شمسی"
            onKeyDown={keyboard}
          >
            {Array.from(
              { length: Math.ceil((offset + length) / 7) },
              (_, week) => (
                <div role="row" className="calendar-week" key={week}>
                  {Array.from({ length: 7 }, (_, weekday) => {
                    const day = week * 7 + weekday - offset + 1;
                    const active =
                      selected?.year === cursor.year &&
                      selected?.month === cursor.month &&
                      selected?.day === day;
                    const current =
                      today.year === cursor.year &&
                      today.month === cursor.month &&
                      today.day === day;
                    return (
                      <div
                        role="gridcell"
                        key={weekday}
                        aria-selected={
                          day >= 1 && day <= length ? active : undefined
                        }
                      >
                        {day >= 1 && day <= length && (
                          <button
                            type="button"
                            tabIndex={cursor.day === day ? 0 : -1}
                            className={`${active ? "selected" : ""} ${current ? "today" : ""}`}
                            aria-current={current ? "date" : undefined}
                            aria-label={`روز ${persianDigits(day)} ${persianMonths[cursor.month - 1]} ${persianDigits(cursor.year)}`}
                            onClick={() => choose(day)}
                          >
                            {persianDigits(day)}
                          </button>
                        )}
                      </div>
                    );
                  })}
                </div>
              ),
            )}
          </div>
          {withTime && (
            <label className="calendar-time">
              ساعت به وقت تهران
              <input
                aria-label="ساعت به وقت تهران"
                dir="ltr"
                inputMode="numeric"
                value={persianDigits(time)}
                maxLength={5}
                onChange={(event) =>
                  onChange(
                    `${dayText(selected ?? cursor)} ${asciiDigits(event.target.value)}`,
                  )
                }
              />
            </label>
          )}
          <div className="calendar-footer">
            <button
              type="button"
              className="text-button"
              onClick={() => {
                setCursor(today);
                onChange(dayText(today) + (withTime ? ` ${time}` : ""));
                if (!withTime) close();
              }}
            >
              انتخاب امروز
            </button>
            <button
              type="button"
              className="text-button"
              onClick={() => {
                onChange("");
                close();
              }}
            >
              پاک کردن
            </button>
            {withTime && (
              <button type="button" className="text-button" onClick={close}>
                تأیید تاریخ
              </button>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
