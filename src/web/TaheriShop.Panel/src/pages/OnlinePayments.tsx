import { CardTransferPanel } from "./CardTransfers";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { ApiError, api, message } from "../api";
import { useSession } from "../session";
import { Notice, SectionTitle, date } from "../ui";
import { MoneyInput } from "../components/MoneyInput";
import { rial } from "./Customers";
import type { Plan } from "./ReturnsInstallments";

type Payment = {
  id: string;
  target: string;
  status: string;
  amount: string;
  paymentUrl?: string;
  documentId?: string;
  reference?: string;
  createdAtUtc: string;
  lastError?: string;
  customerName: string;
};
const status: Record<string, string> = {
  Creating: "نتیجه ایجاد پرداخت در حال بررسی",
  Pending: "در انتظار پرداخت",
  Completed: "پرداخت تأیید و در حساب ثبت شد",
  Failed: "ناموفق یا لغوشده",
  NeedsReview: "نیازمند بررسی؛ دوباره پرداخت نکنید",
};
export function OnlinePayments({ own = true }: { own?: boolean }) {
  const { user } = useSession();
  const { paymentId } = useParams();
  const navigate = useNavigate();
  const [items, setItems] = useState<Payment[]>([]);
  const [enabled, setEnabled] = useState(false);
  const [invoices, setInvoices] = useState<
    { id: string; outstanding: string }[]
  >([]);
  const [plans, setPlans] = useState<Plan[]>([]);
  const [amount, setAmount] = useState("");
  const [target, setTarget] = useState("Account");
  const [invoice, setInvoice] = useState("");
  const [due, setDue] = useState("");
  const [invoicePage, setInvoicePage] = useState(1);
  const [invoiceTotal, setInvoiceTotal] = useState(0);
  const [debt, setDebt] = useState("0");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const request = useRef<any>(null);
  const [codes, setCodes] = useState<Record<string, string>>({});
  const allowed = own
    ? user?.roles.includes("Customer")
    : user?.permissions.includes("payments.record");
  async function load() {
    const data = await api.get<{ enabled: boolean; items: Payment[] }>(
      own ? "/my/online-payments" : "/finance/online-payments",
    );
    setEnabled(data.enabled);
    setItems(data.items);
    if (own) {
      const [ledger, open, installments] = await Promise.all([
        api.get<{ balance: string }>("/my/statement"),
        api.get<{
          items: { id: string; outstanding: string }[];
          totalCount: number;
        }>(`/my/online-invoices?page=${invoicePage}`),
        api.get<Plan[]>("/my/installment-plans"),
      ]);
      // Keep the server's decimal string intact, including any fractional legacy balance.
      setDebt(ledger.balance.startsWith("-") ? ledger.balance.slice(1) : "0");
      setInvoices(open.items);
      setInvoiceTotal(open.totalCount);
      setPlans(installments);
      if (paymentId) {
        const selected = await api.get<Payment>(
          `/my/online-payments/${paymentId}`,
        );
        setItems((rows) =>
          rows.some((p) => p.id === selected.id) ? rows : [selected, ...rows],
        );
      }
    }
  }
  useEffect(() => {
    if (!allowed) return;
    void load().catch((e) => setError(message(e)));
    const timer = setInterval(() => void load().catch(() => {}), 15000);
    return () => clearInterval(timer);
  }, [own, paymentId, allowed, invoicePage]);
  async function submit(e?: FormEvent) {
    e?.preventDefault();
    setError("");
    setBusy(true);
    if (!request.current)
      request.current = {
        operationId: crypto.randomUUID(),
        target,
        amount: target === "Account" ? amount : null,
        invoiceId: target === "Invoice" ? invoice : null,
        dueId: target === "Installment" ? due : null,
      };
    try {
      const p = await api.send<Payment>("/my/online-payments", request.current);
      setUncertain(false);
      request.current = null;
      await load();
      navigate(`/my/online-payments/${p.id}`);
      if (p.paymentUrl) window.location.assign(p.paymentUrl);
    } catch (e) {
      setError(message(e));
      if (e instanceof ApiError && [400, 403, 404, 409].includes(e.status)) {
        setUncertain(false);
        request.current = null;
        await load();
      } else setUncertain(true);
    } finally {
      setBusy(false);
    }
  }
  async function action(p: Payment, kind: "check" | "cancel") {
    setBusy(true);
    setError("");
    try {
      await api.send(
        `${own ? "/my" : "/finance"}/online-payments/${p.id}/${kind}`,
        own ? {} : { paymentCode: codes[p.id] ?? "" },
      );
      await load();
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  if (!allowed) return <Notice>اجازه دسترسی به این بخش را ندارید.</Notice>;
  const active = items.some((p) => !["Completed", "Failed"].includes(p.status));
  return (
    <>
      <SectionTitle
        title={own ? "پرداخت حساب و اعلام رسید" : "پیگیری پرداخت‌های آنلاین"}
        description="پرداخت با پی‌پینگ؛ تمام مبالغ به ریال و کارمزد بر عهده فروشگاه است."
      />
      {own && <CardTransferPanel />}
      {error && <Notice>{error}</Notice>}
      {!enabled && (
        <Notice kind="info">
          درگاه پرداخت آنلاین هنوز فعال نشده است؛ پس از تکمیل تنظیمات فروشگاه
          امکان پرداخت فراهم می‌شود.
        </Notice>
      )}
      {own && (
        <section className="card">
          <p>بدهی فعلی حساب: {rial(debt)} ریال</p>
          <p>
            پرداخت به حساب کلی ممکن است تا زمان تخصیص مدیر، به فاکتور مشخصی
            تخصیص نداشته باشد.
          </p>
          {active && (
            <Notice kind="info">
              پرداخت باز دارید؛ نتیجه همان پرداخت را بررسی یا آن را در درگاه لغو
              کنید. پرداخت تازه ایجاد نکنید.
            </Notice>
          )}
          {uncertain && (
            <Notice kind="info">
              نتیجه درخواست روشن نیست. برای بازیابی همان پرداخت، بدون تغییر
              اطلاعات روی «بررسی همان درخواست» بزنید.
              <button disabled={busy} onClick={() => void submit()}>
                بررسی همان درخواست
              </button>
            </Notice>
          )}
          <form onSubmit={submit}>
            <fieldset
              disabled={busy || !enabled || active || uncertain}
              className="finance-fieldset"
            >
              <label className="field">
                مقصد پرداخت
                <select
                  value={target}
                  onChange={(e) => setTarget(e.target.value)}
                >
                  <option value="Account">مبلغ دلخواه به حساب کلی</option>
                  <option value="Invoice">مانده کامل یک فاکتور</option>
                  <option value="Installment">مانده کامل یک قسط</option>
                </select>
              </label>
              {target === "Account" && (
                <label className="field">
                  مبلغ پرداخت به ریال
                  <MoneyInput
                    required
                    inputMode="numeric"
                    value={amount}
                    onChange={(e) => setAmount(e.target.value)}
                  />
                </label>
              )}
              {target === "Invoice" && (
                <label className="field">
                  فاکتور
                  <select
                    required
                    value={invoice}
                    onChange={(e) => setInvoice(e.target.value)}
                  >
                    <option value="">انتخاب فاکتور</option>
                    {invoices
                      .filter((i) => i.outstanding !== "0")
                      .map((i) => (
                        <option key={i.id} value={i.id}>
                          فاکتور {i.id}؛ مانده {rial(i.outstanding)} ریال
                        </option>
                      ))}
                  </select>
                </label>
              )}
              {target === "Invoice" && (
                <div>
                  <button
                    type="button"
                    disabled={invoicePage === 1}
                    onClick={() => {
                      setInvoice("");
                      setInvoicePage((p) => p - 1);
                    }}
                  >
                    فاکتورهای جدیدتر
                  </button>
                  <button
                    type="button"
                    disabled={invoicePage * 25 >= invoiceTotal}
                    onClick={() => {
                      setInvoice("");
                      setInvoicePage((p) => p + 1);
                    }}
                  >
                    فاکتورهای قدیمی‌تر
                  </button>
                </div>
              )}
              {target === "Installment" && (
                <label className="field">
                  قسط
                  <select
                    required
                    value={due}
                    onChange={(e) => setDue(e.target.value)}
                  >
                    <option value="">انتخاب قسط</option>
                    {plans
                      .filter((p) => !p.cancelled)
                      .flatMap((p) =>
                        p.dues
                          .filter((d) => d.remaining !== "0")
                          .map((d) => (
                            <option key={d.id} value={d.id}>
                              قسط {d.number}؛{" "}
                              {p.invoiceId
                                ? `فاکتور ${p.invoiceId}`
                                : "حساب کلی"}
                              ؛ {date(d.dueAtUtc)}؛ {rial(d.remaining)} ریال
                            </option>
                          )),
                      )}
                  </select>
                </label>
              )}
              <button className="primary">پرداخت با پی‌پینگ</button>
            </fieldset>
          </form>
        </section>
      )}
      {items.length === 0 && (
        <Notice kind="info">تلاش پرداخت آنلاینی ثبت نشده است.</Notice>
      )}
      {items.map((p) => (
        <section className="card" key={p.id}>
          <h2>{status[p.status] ?? "وضعیت در حال بررسی"}</h2>
          {!own && <p>مشتری: {p.customerName}</p>}
          <p>
            مبلغ: {rial(p.amount)} ریال؛ زمان درخواست: {date(p.createdAtUtc)}
          </p>
          <p>
            شناسه درخواست: <bdi dir="ltr">{p.id}</bdi>
          </p>
          {p.reference && (
            <p>
              شماره پیگیری: <bdi>{p.reference}</bdi>
            </p>
          )}
          {p.documentId && (
            <Link to={`${own ? "/my" : "/finance"}/documents/${p.documentId}`}>
              مشاهده واریزی ثبت‌شده
            </Link>
          )}
          {p.paymentUrl && own && (
            <a className="primary" href={p.paymentUrl}>
              ادامه همان پرداخت در پی‌پینگ
            </a>
          )}
          {!["Completed", "Failed"].includes(p.status) && (
            <>
              <p>
                تا مشخص‌شدن نتیجه، پرداخت را تکرار نکنید. اگر درگاه بسته شد، از
                همین صفحه نتیجه را بررسی کنید.
              </p>
              {!own && (
                <label className="field">
                  کد پرداخت پی‌پینگ؛ برای بازیابی درخواست با نتیجه نامشخص
                  <input
                    value={codes[p.id] ?? ""}
                    maxLength={100}
                    onChange={(e) =>
                      setCodes((v) => ({ ...v, [p.id]: e.target.value }))
                    }
                  />
                </label>
              )}
              <button
                disabled={busy || !enabled}
                onClick={() => void action(p, "check")}
              >
                بررسی نتیجه پرداخت
              </button>
              {own && p.paymentUrl && (
                <button
                  disabled={busy || !enabled}
                  onClick={() => void action(p, "cancel")}
                >
                  لغو پرداخت در درگاه
                </button>
              )}
            </>
          )}
        </section>
      ))}
    </>
  );
}
