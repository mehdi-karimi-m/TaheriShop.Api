import {
  useEffect,
  useId,
  useRef,
  useState,
  type InputHTMLAttributes,
} from "react";
import { api } from "../api";
export type Suggestion = { id: string; label: string; detail?: string };
export function SearchField({
  label,
  source,
  onChoose,
  value,
  onChange,
  ...props
}: InputHTMLAttributes<HTMLInputElement> & {
  label: string;
  source: string;
  onChoose: (s: Suggestion) => void;
}) {
  const id = useId();
  const [items, setItems] = useState<Suggestion[]>([]);
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(-1);
  const [status, setStatus] = useState("");
  const revision = useRef(0);
  const [composing, setComposing] = useState(false);
  const text = String(value ?? "").trim();
  useEffect(() => {
    const current = ++revision.current;
    setItems([]);
    setActive(-1);
    setStatus("");
    if (composing || Array.from(text).length < 3 || text.length > 200) return;
    const timer = setTimeout(() => {
      api
        .get<Suggestion[]>(
          `/suggestions/${source}?search=${encodeURIComponent(text)}`,
        )
        .then((rows) => {
          if (revision.current !== current) return;
          setItems(rows.slice(0, 10));
          setStatus(
            rows.length
              ? `تعداد ${Math.min(rows.length, 10)} پیشنهاد موجود است.`
              : "پیشنهادی پیدا نشد.",
          );
        })
        .catch(() => {
          if (revision.current === current)
            setStatus(
              "دریافت پیشنهادها ممکن نشد؛ جستجوی معمولی همچنان در دسترس است.",
            );
        });
    }, 250);
    return () => clearTimeout(timer);
  }, [text, source, composing]);
  useEffect(() => {
    if (active >= 0 && open)
      document
        .getElementById(`${id}-option-${active}`)
        ?.scrollIntoView({ block: "nearest" });
  }, [active, open, id]);
  function choose(s: Suggestion) {
    ++revision.current;
    setOpen(false);
    setItems([]);
    onChoose(s);
  }
  return (
    <div className="field autocomplete-field">
      <label htmlFor={id}>{label}</label>
      <input
        {...props}
        maxLength={props.maxLength ?? 200}
        id={id}
        aria-label={label}
        value={value}
        onChange={(e) => {
          setOpen(true);
          onChange?.(e);
        }}
        role="combobox"
        aria-autocomplete="list"
        aria-expanded={open && items.length > 0}
        aria-controls={`${id}-list`}
        aria-activedescendant={
          active >= 0 && open ? `${id}-option-${active}` : undefined
        }
        autoComplete="off"
        onCompositionStart={() => setComposing(true)}
        onCompositionEnd={() => setComposing(false)}
        onFocus={() => setOpen(true)}
        onBlur={() => setOpen(false)}
        onKeyDown={(e) => {
          if (e.key === "Escape") {
            setOpen(false);
            setActive(-1);
            return;
          }
          if (!items.length || !open || e.nativeEvent.isComposing) {
            props.onKeyDown?.(e);
            return;
          }
          if (e.key === "ArrowDown") {
            e.preventDefault();
            setActive((i) => (i + 1) % items.length);
          }
          if (e.key === "ArrowUp") {
            e.preventDefault();
            setActive((i) => (i <= 0 ? items.length : i) - 1);
          }
          if (e.key === "Enter" && active >= 0) {
            e.preventDefault();
            choose(items[active]);
          } else if (e.key === "Enter") props.onKeyDown?.(e);
        }}
      />
      {open && items.length > 0 && (
        <ul
          id={`${id}-list`}
          role="listbox"
          className="search-suggestions"
          dir="rtl"
        >
          {items.map((s, i) => (
            <li
              key={s.id}
              id={`${id}-option-${i}`}
              role="option"
              aria-selected={i === active}
              onMouseDown={(e) => e.preventDefault()}
              onClick={() => choose(s)}
            >
              <span>{s.label}</span>
              {s.detail && <small>{s.detail}</small>}
            </li>
          ))}
        </ul>
      )}
      {open && status && (
        <small className="suggestion-status" role="status">
          {status}
        </small>
      )}
    </div>
  );
}
