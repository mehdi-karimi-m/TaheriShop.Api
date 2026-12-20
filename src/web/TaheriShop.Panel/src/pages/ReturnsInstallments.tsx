import { useEffect, useRef, useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ApiError, api, message } from "../api";
import { useSession } from "../session";
import { Field, Notice, SectionTitle, date } from "../ui";
import { PersianDatePicker } from "../components/PersianDatePicker";
import {
  businessTimeZone,
  dayText,
  persianDay,
  startOfPersianDayUtc,
} from "../persianDate";
import { rial } from "./Customers";
import { CustomerPicker, FinanceLinks, usePosting } from "./Finance";

export type Plan = {
  id: string;
  invoiceId: string | null;
  period: string;
  principal: string;
  cancelled: boolean;
  cancellationReason: string | null;
  dues: {
    id: string;
    number: number;
    dueAtUtc: string;
    amount: string;
    paid: string;
    remaining: string;
    overdue: boolean;
    payments: { documentId: string; amount: string; reversed?: boolean }[];
  }[];
};
const today = () => dayText(persianDay(new Date(), businessTimeZone));
export function NewReturn() {
  const { user } = useSession();
  const [params] = useSearchParams();
  const [invoiceId, setInvoiceId] = useState(params.get("invoiceId") ?? "");
  const [doc, setDoc] = useState<any>();
  const [quantities, setQuantities] = useState<string[]>([]);
  const [occurred, setOccurred] = useState(today);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [operation] = useState(() => crypto.randomUUID());
  const posting = usePosting("/finance/returns");
  async function load() {
    setError("");
    setDoc(undefined);
    try {
      const result = await api.get<any>(`/finance/documents/${invoiceId}`);
      if (result.kind !== "Invoice" || result.reversedById)
        throw new Error("فاکتور معتبر و برگشت‌نخورده انتخاب کنید.");
      setDoc(result);
      setQuantities(result.snapshot.invoice.lines.map(() => ""));
    } catch (e) {
      setError(message(e));
    }
  }
  useEffect(() => {
    if (params.get("invoiceId")) void load();
  }, []);
  async function save(e: FormEvent) {
    e.preventDefault();
    const instant = startOfPersianDayUtc(occurred);
    if (!instant) {
      setError("تاریخ شمسی معتبر وارد کنید.");
      return;
    }
    await posting.post({
      operationId: operation,
      customerId: doc.customerId,
      invoiceId: doc.id,
      occurredAtUtc: instant,
      reason,
      lines: quantities
        .map((quantity, lineIndex) => ({
          lineIndex,
          quantity: Number(quantity),
        }))
        .filter((l) => l.quantity > 0),
    });
  }
  if (!user?.permissions.includes("returns.manage"))
    return <Notice>اجازه مدیریت مرجوعی‌ها را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title="ثبت مرجوعی"
        description="مرجوعی به قیمت نهایی فاکتور و سهم تخفیف آن، بستانکاری حساب ایجاد می‌کند؛ وجهی خودکار بازپرداخت نمی‌شود."
      />
      <FinanceLinks />
      {error && <Notice>{error}</Notice>}
      {posting.feedback}
      <fieldset className="finance-fieldset" disabled={posting.locked}>
        <Field
          label="شماره فاکتور"
          value={invoiceId}
          onChange={(e) => setInvoiceId(e.target.value)}
        />
        <button className="secondary" onClick={() => void load()}>
          دریافت فاکتور
        </button>
      </fieldset>
      {doc && (
        <form className="card" onSubmit={save}>
          <fieldset className="finance-fieldset" disabled={posting.locked}>
            <p>
              مشتری: {doc.snapshot.customer.name}؛ فاکتور شماره {doc.id}
            </p>
            {doc.snapshot.invoice.lines.map((l: any, i: number) => (
              <Field
                key={i}
                label={`تعداد مرجوعی ${l.productName}؛ تعداد خرید ${l.quantity}`}
                type="number"
                min="0"
                max={l.quantity}
                step="1"
                value={quantities[i]}
                onChange={(e) =>
                  setQuantities((q) =>
                    q.map((v, j) => (i === j ? e.target.value : v)),
                  )
                }
              />
            ))}
            <PersianDatePicker
              label="تاریخ مرجوعی"
              value={occurred}
              onChange={setOccurred}
              required
            />
            <Field
              label="دلیل مرجوعی"
              required
              maxLength={1000}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
            <button className="primary">ثبت نهایی مرجوعی</button>
          </fieldset>
        </form>
      )}
    </>
  );
}

export function Installments({ own = false }: { own?: boolean }) {
  const { user } = useSession();
  const [params] = useSearchParams();
  const [customer, setCustomer] = useState(params.get("customerId") ?? "");
  const [plans, setPlans] = useState<Plan[]>([]);
  const [invoiceId, setInvoiceId] = useState(params.get("invoiceId") ?? "");
  const [period, setPeriod] = useState("Monthly");
  const [count, setCount] = useState("1");
  const [first, setFirst] = useState(today);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [busy, setBusy] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const pending = useRef<unknown>(undefined);
  const [operation, setOperation] = useState(() => crypto.randomUUID());
  const [cancelReasons, setCancelReasons] = useState<Record<string, string>>(
    {},
  );
  const canManage = !own && user?.permissions.includes("installments.manage");
  async function load() {
    if (!own && !customer) {
      setPlans([]);
      return;
    }
    try {
      setPlans(
        await api.get<Plan[]>(
          own
            ? "/my/installment-plans"
            : `/finance/customers/${customer}/installment-plans`,
        ),
      );
    } catch (e) {
      setError(message(e));
    }
  }
  useEffect(() => {
    setError("");
    void load();
  }, [customer, own]);
  async function create(e: FormEvent) {
    e.preventDefault();
    setError("");
    setSuccess("");
    const d = startOfPersianDayUtc(first);
    if (!d) {
      setError("تاریخ شمسی معتبر وارد کنید.");
      return;
    }
    await postPlan({
      operationId: operation,
      customerId: customer,
      invoiceId: invoiceId || null,
      period,
      count: Number(count),
      firstDueAtUtc: d,
      reason,
    });
  }
  async function postPlan(payload: unknown) {
    if (busy) return;
    pending.current = payload;
    setBusy(true);
    setError("");
    try {
      await api.send("/finance/installment-plans", payload);
      setUncertain(false);
      setSuccess("برنامه اقساط ثبت شد؛ مانده حساب تغییری نکرد.");
      setOperation(crypto.randomUUID());
      await load();
    } catch (e) {
      setError(message(e));
      setUncertain(!(e instanceof ApiError) || e.status >= 500);
    } finally {
      setBusy(false);
    }
  }
  async function cancel(id: string) {
    setBusy(true);
    setError("");
    try {
      await api.send(`/finance/installment-plans/${id}/cancel`, {
        reason: cancelReasons[id],
      });
      await load();
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  if (!own && !user?.permissions.includes("customer-accounts.view"))
    return <Notice>اجازه مشاهده حساب مشتری را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title={own ? "اقساط من" : "مدیریت اقساط"}
        description="برنامه اقساط زمان‌بندی بدهی موجود است و مبلغ جدیدی به بدهی اضافه نمی‌کند."
      />
      {!own && (
        <>
          <FinanceLinks customerId={customer} />
          <fieldset className="finance-fieldset" disabled={busy || uncertain}>
            <CustomerPicker value={customer} onChange={setCustomer} />
          </fieldset>
        </>
      )}
      {error && <Notice>{error}</Notice>}
      {success && <Notice kind="success">{success}</Notice>}
      {uncertain && (
        <Notice kind="info">
          نتیجه ثبت مشخص نیست؛ برای جلوگیری از ثبت تکراری، همان درخواست را
          دوباره ارسال کنید.
          <button
            type="button"
            className="secondary"
            disabled={busy}
            onClick={() => void postPlan(pending.current)}
          >
            تلاش دوباره برای همان برنامه
          </button>
        </Notice>
      )}
      {canManage && customer && (
        <form className="card" onSubmit={create}>
          <fieldset className="finance-fieldset" disabled={busy || uncertain}>
            <h2>تنظیم برنامه جدید</h2>
            <Field
              label="شماره فاکتور؛ برای حساب کلی خالی بگذارید"
              value={invoiceId}
              onChange={(e) => setInvoiceId(e.target.value)}
            />
            <label className="field">
              دوره اقساط
              <select
                aria-label="دوره اقساط"
                value={period}
                onChange={(e) => setPeriod(e.target.value)}
              >
                <option value="Monthly">ماهانه</option>
                <option value="Weekly">هفتگی</option>
              </select>
            </label>
            <Field
              label="تعداد اقساط"
              type="number"
              min="1"
              step="1"
              required
              value={count}
              onChange={(e) => setCount(e.target.value)}
            />
            <PersianDatePicker
              label="اولین سررسید"
              value={first}
              onChange={setFirst}
              required
            />
            <Field
              label="دلیل تنظیم برنامه"
              required
              maxLength={1000}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
            <button className="primary">ثبت برنامه اقساط</button>
          </fieldset>
        </form>
      )}
      {plans.length === 0 && (
        <Notice kind="info">برنامه اقساطی ثبت نشده است.</Notice>
      )}
      {plans.map((p) => (
        <section className="card" key={p.id}>
          <h2>
            {p.invoiceId
              ? `اقساط فاکتور شماره ${p.invoiceId}`
              : "اقساط حساب کلی"}
          </h2>
          <p>
            وضعیت: {p.cancelled ? "متوقف‌شده؛ سوابق محفوظ است" : "فعال"}؛ مبلغ
            برنامه: {rial(p.principal)} ریال
          </p>
          {p.cancelled && <p>دلیل توقف: {p.cancellationReason}</p>}
          <div className="table-scroll">
            <table dir="rtl">
              <thead>
                <tr>
                  <th>قسط</th>
                  <th>سررسید</th>
                  <th>مبلغ ریال</th>
                  <th>پرداخت‌شده</th>
                  <th>باقی‌مانده</th>
                  <th>وضعیت</th>
                </tr>
              </thead>
              <tbody>
                {p.dues.map((d) => (
                  <tr key={d.id}>
                    <td>قسط {d.number}</td>
                    <td>{date(d.dueAtUtc)}</td>
                    <td>{rial(d.amount)}</td>
                    <td>{rial(d.paid)}</td>
                    <td>{rial(d.remaining)}</td>
                    <td>
                      {d.remaining === "0"
                        ? "تسویه"
                        : d.overdue
                          ? "سررسید گذشته"
                          : "در انتظار پرداخت"}
                      {d.payments.map((a) => (
                        <p key={a.documentId}>
                          <Link
                            to={`${own ? "/my/documents" : "/finance/documents"}/${a.documentId}`}
                          >
                            واریزی شماره {a.documentId}
                            {a.reversed ? "؛ برگشت‌شده" : ""}
                          </Link>
                        </p>
                      ))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {canManage && !p.cancelled && (
            <form
              onSubmit={(e) => {
                e.preventDefault();
                void cancel(p.id);
              }}
            >
              <Field
                label="دلیل توقف برنامه"
                required
                maxLength={1000}
                value={cancelReasons[p.id] ?? ""}
                onChange={(e) =>
                  setCancelReasons((v) => ({ ...v, [p.id]: e.target.value }))
                }
              />
              <button className="secondary" disabled={busy || uncertain}>
                توقف برنامه با حفظ سابقه
              </button>
            </form>
          )}
        </section>
      ))}
    </>
  );
}
