import { useLayoutEffect, useRef, type InputHTMLAttributes } from "react";
export function rawMoney(value: string) {
  return value
    .replace(/[۰-۹٠-٩]/g, (c) =>
      String(
        "۰۱۲۳۴۵۶۷۸۹".includes(c)
          ? "۰۱۲۳۴۵۶۷۸۹".indexOf(c)
          : "٠١٢٣٤٥٦٧٨٩".indexOf(c),
      ),
    )
    .replace(/[,٬]/g, "");
}
export function groupedMoney(value: string) {
  const raw = rawMoney(value);
  if (!/^-?\d*(?:\.\d*)?$/.test(raw)) return raw;
  const [whole, fraction] = raw.split(".");
  return (
    whole.replace(/\B(?=(\d{3})+(?!\d))/g, ",") +
    (fraction === undefined ? "" : `.${fraction}`)
  );
}
export function MoneyInput({
  value,
  onChange,
  onKeyDown,
  ...props
}: InputHTMLAttributes<HTMLInputElement>) {
  const input = useRef<HTMLInputElement>(null);
  const caret = useRef<number | null>(null);
  useLayoutEffect(() => {
    if (caret.current !== null && input.current === document.activeElement) {
      input.current?.setSelectionRange(caret.current, caret.current);
      caret.current = null;
    }
  });
  return (
    <input
      {...props}
      ref={input}
      type="text"
      dir="ltr"
      value={groupedMoney(String(value ?? ""))}
      onKeyDown={(e) => {
        onKeyDown?.(e);
        const el = e.currentTarget;
        const pos = el.selectionStart ?? 0;
        if (!e.defaultPrevented && pos === el.selectionEnd) {
          if (e.key === "Backspace" && el.value[pos - 1] === ",")
            el.setSelectionRange(pos - 1, pos - 1);
          if (e.key === "Delete" && el.value[pos] === ",")
            el.setSelectionRange(pos + 1, pos + 1);
        }
      }}
      onChange={(e) => {
        const el = e.currentTarget;
        const logical = rawMoney(
          el.value.slice(0, el.selectionStart ?? el.value.length),
        ).length;
        const raw = rawMoney(el.value);
        const formatted = groupedMoney(raw);
        let position = 0,
          characters = 0;
        while (position < formatted.length && characters < logical) {
          if (formatted[position] !== ",") characters++;
          position++;
        }
        caret.current = position;
        el.value = raw;
        onChange?.(e);
        el.value = formatted;
        el.setSelectionRange(position, position);
      }}
    />
  );
}
