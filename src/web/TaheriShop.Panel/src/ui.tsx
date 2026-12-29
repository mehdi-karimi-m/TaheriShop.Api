import { MoneyInput } from "./components/MoneyInput";
import { formatPersianDateTime as date } from "./persianDate";
import {
  useId,
  useState,
  type InputHTMLAttributes,
  type ReactNode,
} from "react";
import { Eye, EyeOff, LoaderCircle, ShieldCheck } from "lucide-react";
export function Field({
  label,
  hint,
  money = false,
  ...props
}: InputHTMLAttributes<HTMLInputElement> & {
  label: string;
  hint?: string;
  money?: boolean;
}) {
  const generatedId = useId();
  const id = props.id ?? generatedId;
  const Input = money ? MoneyInput : "input";
  return (
    <div className="field">
      <label htmlFor={id}>
        {label}
        {props.required && <em aria-hidden="true"> *</em>}
      </label>
      <Input
        {...props}
        id={id}
        aria-label={label}
        aria-describedby={hint ? `${id}-hint` : undefined}
      />
      {hint && <small id={`${id}-hint`}>{hint}</small>}
    </div>
  );
}
export function Password({
  label = "رمز عبور",
  ...props
}: Omit<InputHTMLAttributes<HTMLInputElement>, "type"> & { label?: string }) {
  const [visible, setVisible] = useState(false);
  const generatedId = useId();
  const id = props.id ?? generatedId;
  return (
    <div className="field">
      <label htmlFor={id}>
        {label}
        {props.required && <em aria-hidden="true"> *</em>}
      </label>
      <span className="password-field">
        <input
          {...props}
          id={id}
          aria-label={label}
          type={visible ? "text" : "password"}
          dir="ltr"
        />
        <button
          type="button"
          className="icon-button"
          aria-label={visible ? "پنهان کردن رمز" : "نمایش رمز عبور"}
          onClick={() => setVisible(!visible)}
        >
          {visible ? <EyeOff size={19} /> : <Eye size={19} />}
        </button>
      </span>
    </div>
  );
}
export function Notice({
  children,
  kind = "error",
}: {
  children: ReactNode;
  kind?: "error" | "success" | "info";
}) {
  return (
    <div
      className={`notice ${kind}`}
      role={kind === "error" ? "alert" : "status"}
    >
      {children}
    </div>
  );
}
export function Busy({ label = "در حال دریافت اطلاعات…" }: { label?: string }) {
  return (
    <div className="busy" role="status">
      <LoaderCircle className="spin" size={22} />
      {label}
    </div>
  );
}
export function SectionTitle({
  title,
  description,
  children,
}: {
  title: string;
  description: string;
  children?: ReactNode;
}) {
  return (
    <header className="section-title">
      <div>
        <p className="eyebrow">حساب کاربری طاهری‌شاپ</p>
        <h1>{title}</h1>
        <p>{description}</p>
      </div>
      {children}
    </header>
  );
}
export function Brand({ compact = false }: { compact?: boolean }) {
  return (
    <div className="brand">
      <div className="brand-mark" aria-hidden="true">
        ط
      </div>
      <div>
        <strong>طاهری‌شاپ</strong>
        {!compact && <span>همراه خوش‌حساب شما</span>}
      </div>
    </div>
  );
}
export function SecurityBadge() {
  return (
    <span className="security-badge">
      <ShieldCheck size={17} />
      ورود امن به حساب شما
    </span>
  );
}
export const roleLabel = (role: string) =>
  ({ SuperAdmin: "مدیر کل", Operator: "اپراتور", Customer: "مشتری" })[role] ??
  "نقش ناشناخته";
export const permissionLabels: Record<string, string> = {
  "invoices.create": "ثبت فاکتور",
  "card-receipts.review": "بررسی و تأیید رسیدهای کارت‌به‌کارت",
  "payments.record": "ثبت واریزی",
  "products.create": "تعریف محصول",
  "products.edit": "ویرایش محصولات",
  "categories.manage": "مدیریت دسته‌بندی‌ها",
  "pricing.manage": "مدیریت قیمت‌گذاری",
  "products.view": "مشاهده محصولات",
  "customer-accounts.view": "مشاهده حساب مشتریان",
  "customers.manage": "مدیریت مشتریان",
  "returns.manage": "مدیریت مرجوعی‌ها",
  "installments.manage": "مدیریت اقساط",
  "transactions.correct": "ثبت اصلاحیه حساب",
};
export { formatPersianDateTime as date } from "./persianDate";
export function suspensionLabel(until: string | null, indefinitely: boolean) {
  return indefinitely
    ? "تعلیق تا فعال‌سازی دستی"
    : until && new Date(until) > new Date()
      ? `تعلیق تا ${date(until)}`
      : "بدون تعلیق";
}
export function normalizeDigits(value: string) {
  return value.replace(/[۰-۹٠-٩]/g, (char) =>
    String(
      "۰۱۲۳۴۵۶۷۸۹".includes(char)
        ? "۰۱۲۳۴۵۶۷۸۹".indexOf(char)
        : "٠١٢٣٤٥٦٧٨٩".indexOf(char),
    ),
  );
}
