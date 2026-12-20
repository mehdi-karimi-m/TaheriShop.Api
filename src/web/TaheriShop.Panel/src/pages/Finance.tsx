import { SearchField } from "../components/SearchField";
import { useEffect, useRef, useState, type FormEvent } from "react";
import {
  Link,
  useNavigate,
  useParams,
  useSearchParams,
} from "react-router-dom";
import { ApiError, api, message } from "../api";
import { useSession } from "../session";
import {
  Busy,
  Field,
  normalizeDigits,
  Notice,
  SectionTitle,
  date,
} from "../ui";
import { PersianDatePicker } from "../components/PersianDatePicker";
import {
  businessTimeZone,
  dayText,
  persianDay,
  startOfPersianDayUtc,
} from "../persianDate";
import { rial } from "./Customers";

type Posted = {
  id: string;
  operationId: string;
  balanceAfter: string | null;
  replayed: boolean;
};
type Row = {
  id: string;
  kind: string;
  amount: string;
  occurredAtUtc: string;
  recordedAtUtc: string;
  reason: string;
  reversedById?: string;
};
type Document = Row & {
  customerId: string;
  actorId: string;
  transactionId: string;
  balanceAfter: string;
  snapshot: any;
  invoiceOutstanding: string | null;
  paymentUnallocated: string | null;
  replacesDocumentId?: string;
  reversesDocumentId?: string;
  replacedById?: string;
  allocations: {
    id: string;
    invoiceId: string;
    paymentId: string;
    amount: string;
    releasedById?: string;
  }[];
};
type Page = { items: Row[]; pageSize: number; totalCount: number };
type Customer = { id: string; name: string; mobile: string };
type Product = { id: string; name: string; cashPrice: string };
type InvoiceLine = {
  productId: string;
  productName: string;
  quantity: string;
  cashPriceOverride: string;
  percentageOverride: string;
};
type Preview = {
  quoteHash: string;
  snapshot: {
    mode: string;
    count: number;
    lines: {
      productId: string;
      productName: string;
      quantity: number;
      baseCashPrice: string;
      basePercentage: string | null;
      cashPrice: string;
      percentage: string;
      unitPrice: string;
      total: string;
    }[];
    subtotal: string;
    discount: string;
    total: string;
  };
};
const label = (kind: string) =>
  ({
    Invoice: "فاکتور",
    Payment: "واریزی",
    Adjustment: "اصلاحیه حساب",
    Reversal: "برگشت سند",
    Return: "مرجوعی",
  })[kind] ?? "سند";
const today = () => dayText(persianDay(new Date(), businessTimeZone));
function useAccess() {
  const { user } = useSession();
  return (permission: string) => user!.permissions.includes(permission);
}
export function FinanceLinks({ customerId = "" }: { customerId?: string }) {
  const can = useAccess();
  const suffix = customerId ? `?customerId=${customerId}` : "";
  return (
    <nav className="catalog-navigation" aria-label="بخش‌های مالی">
      {can("invoices.create") && (
        <Link className="secondary" to={`/finance/invoices/new${suffix}`}>
          ثبت فاکتور
        </Link>
      )}
      {can("payments.record") && (
        <Link className="secondary" to={`/finance/payments/new${suffix}`}>
          ثبت واریزی
        </Link>
      )}
      {can("returns.manage") && (
        <Link className="secondary" to="/finance/returns/new">
          ثبت مرجوعی
        </Link>
      )}
      {can("customer-accounts.view") && (
        <Link className="secondary" to={`/finance/installments${suffix}`}>
          مدیریت اقساط
        </Link>
      )}
      {can("transactions.correct") && (
        <Link className="secondary" to={`/finance/adjustments/new${suffix}`}>
          ثبت اصلاحیه حساب
        </Link>
      )}
      {can("customer-accounts.view") && (
        <Link
          className="secondary"
          to={customerId ? `/finance/customers/${customerId}` : "/finance"}
        >
          فهرست اسناد
        </Link>
      )}
    </nav>
  );
}
export function CustomerPicker({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}) {
  const [search, setSearch] = useState("");
  const [rows, setRows] = useState<Customer[]>([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  async function find() {
    setBusy(true);
    setError("");
    try {
      setRows(
        await api.get(
          `/finance/customers?search=${encodeURIComponent(search.trim())}`,
        ),
      );
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  return (
    <section className="finance-customer-picker">
      <div className="catalog-search">
        <SearchField
          source="finance-customers"
          onChoose={(s) => {
            setSearch(s.label);
            onChange(s.id);
          }}
          label="جستجوی نام، همراه یا کد مشتری"
          value={search}
          maxLength={200}
          onChange={(e) => setSearch(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") {
              e.preventDefault();
              void find();
            }
          }}
        />
        <button
          type="button"
          className="secondary"
          disabled={busy || !search.trim()}
          onClick={() => void find()}
        >
          جستجوی مشتری
        </button>
      </div>
      {error && <Notice>{error}</Notice>}
      <label className="field">
        انتخاب مشتری
        <select
          aria-label="انتخاب مشتری"
          required
          value={value}
          onChange={(e) => onChange(e.target.value)}
        >
          <option value="">مشتری را انتخاب کنید</option>
          {value && !rows.some((r) => r.id === value) && (
            <option value={value}>مشتری شماره {value}</option>
          )}
          {rows.map((c) => (
            <option key={c.id} value={c.id}>
              مشتری {c.name} ـ {c.mobile}
            </option>
          ))}
        </select>
      </label>
    </section>
  );
}
export function usePosting(path: string) {
  const newPath =
    path === "/finance/invoices"
      ? "/finance/invoices/new"
      : path === "/finance/payments"
        ? "/finance/payments/new"
        : path === "/finance/returns"
          ? "/finance/returns/new"
          : path === "/finance/adjustments"
            ? "/finance/adjustments/new"
            : null;
  const can = useAccess();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [result, setResult] = useState<Posted>();
  const [uncertain, setUncertain] = useState(false);
  const pending = useRef<unknown>(undefined);
  async function post(payload: unknown) {
    if (busy || result) return;
    pending.current = payload;
    setBusy(true);
    setError("");
    try {
      setResult(await api.send<Posted>(path, payload));
      setUncertain(false);
    } catch (e) {
      setError(message(e));
      setUncertain(!(e instanceof ApiError) || e.status >= 500);
    } finally {
      setBusy(false);
    }
  }
  const feedback = (
    <>
      {error && <Notice>{error}</Notice>}
      {uncertain && (
        <Notice kind="info">
          نتیجه ثبت هنوز مشخص نیست. برای جلوگیری از ثبت دوباره، اطلاعات قفل
          شده‌اند؛ تلاش دوباره همان شناسه و همان درخواست را ارسال می‌کند.
          <button
            type="button"
            className="secondary"
            disabled={busy}
            onClick={() => void post(pending.current)}
          >
            تلاش دوباره برای همان ثبت
          </button>
        </Notice>
      )}
      {result && (
        <Notice kind="success">
          سند شماره {result.id} ثبت شد.
          {result.balanceAfter !== null && (
            <> مانده پس از ثبت: {rial(result.balanceAfter)} ریال.</>
          )}
          {can("customer-accounts.view") && (
            <Link className="secondary" to={`/finance/documents/${result.id}`}>
              مشاهده سند
            </Link>
          )}
          {newPath && (
            <Link className="secondary" to={newPath}>
              شروع ثبت جدید
            </Link>
          )}
        </Notice>
      )}
    </>
  );
  return {
    post,
    busy,
    error,
    result,
    uncertain,
    feedback,
    locked: busy || uncertain || !!result,
  };
}
export function FinancialDesk() {
  const can = useAccess();
  const [customer, setCustomer] = useState("");
  const navigate = useNavigate();
  if (
    !can("customer-accounts.view") &&
    !can("invoices.create") &&
    !can("payments.record") &&
    !can("transactions.correct")
  )
    return <Notice>اجازه دسترسی به بخش مالی را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title="فاکتورها و ثبت‌های مالی"
        description="اسناد مالی با حفظ سابقه و ارتباط مستقیم با گردش حساب ثبت می‌شوند."
      />
      <FinanceLinks />
      {can("customer-accounts.view") && (
        <section className="card form-card">
          <CustomerPicker value={customer} onChange={setCustomer} />
          <button
            className="primary"
            disabled={!customer}
            onClick={() => navigate(`/finance/customers/${customer}`)}
          >
            مشاهده اسناد مشتری
          </button>
        </section>
      )}
    </>
  );
}
export function NewInvoice() {
  const can = useAccess();
  const [params] = useSearchParams();
  const replacement = params.get("replaces");
  const [operation, setOperation] = useState(() => crypto.randomUUID());
  const [customer, setCustomer] = useState(params.get("customerId") ?? "");
  const [occurred, setOccurred] = useState(today);
  const [mode, setMode] = useState("Cash");
  const [count, setCount] = useState("1");
  const [discountKind, setDiscountKind] = useState("Amount");
  const [discountValue, setDiscountValue] = useState("0");
  const [reason, setReason] = useState("");
  const [search, setSearch] = useState("");
  const [products, setProducts] = useState<Product[]>([]);
  const [lines, setLines] = useState<InvoiceLine[]>([]);
  const [preview, setPreview] = useState<Preview>();
  const [error, setError] = useState("");
  const [previewing, setPreviewing] = useState(false);
  const [limits, setLimits] = useState<{
    maximumWeeks: number;
    maximumMonths: number;
  }>();
  const posting = usePosting("/finance/invoices");
  function edit(action: () => void) {
    action();
    setPreview(undefined);
    setError("");
    setOperation(crypto.randomUUID());
  }
  useEffect(() => {
    if (!can("invoices.create")) return;
    let active = true;
    const timer = setTimeout(() => {
      api
        .get<Product[]>(
          `/finance/products?search=${encodeURIComponent(search)}`,
        )
        .then((p) => {
          if (active) setProducts(p);
        })
        .catch((e) => {
          if (active) setError(message(e));
        });
    }, 200);
    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [search]);
  useEffect(() => {
    if (!can("invoices.create")) return;
    api
      .get<{ maximumWeeks: number; maximumMonths: number }>("/catalog/pricing")
      .then(setLimits)
      .catch((e) => setError(message(e)));
    if (replacement)
      api
        .get<Document>(`/finance/documents/${replacement}`)
        .then((d) => {
          if (d.kind !== "Invoice" || !d.reversedById)
            throw new Error(
              "سند جایگزین باید مربوط به فاکتور برگشت‌خورده باشد.",
            );
          const inv = d.snapshot.invoice;
          setCustomer(d.customerId);
          setMode(inv.mode);
          setCount(String(inv.count));
          setDiscountKind(inv.discountKind);
          setDiscountValue(inv.discountValue);
          setLines(
            inv.lines.map((l: any) => ({
              productId: l.productId,
              productName: l.productName,
              quantity: String(l.quantity),
              cashPriceOverride: l.cashPrice,
              percentageOverride: inv.mode === "Cash" ? "" : l.percentage,
            })),
          );
        })
        .catch((e) => setError(message(e)));
  }, [replacement]);
  function payload() {
    const instant = startOfPersianDayUtc(occurred);
    if (!instant) throw new Error("تاریخ شمسی معتبر وارد کنید.");
    if (!customer || !lines.length)
      throw new Error("مشتری و حداقل یک ردیف محصول را انتخاب کنید.");
    return {
      operationId: operation,
      customerId: customer,
      occurredAtUtc: instant,
      mode,
      count: Number(count),
      discountKind,
      discountValue,
      reason,
      quoteHash: preview?.quoteHash ?? null,
      replacesDocumentId: replacement ?? null,
      lines: lines.map((l) => ({
        productId: l.productId,
        quantity: Number(l.quantity),
        cashPriceOverride: l.cashPriceOverride || null,
        percentageOverride:
          mode === "Cash" ? null : l.percentageOverride || null,
      })),
    };
  }
  async function calculate(e: FormEvent) {
    e.preventDefault();
    setError("");
    setPreviewing(true);
    try {
      const p = await api.send<Preview>("/finance/invoices/preview", payload());
      setPreview(p);
    } catch (e) {
      setError(message(e));
    } finally {
      setPreviewing(false);
    }
  }
  function changeLine(index: number, key: keyof InvoiceLine, value: string) {
    edit(() =>
      setLines((rows) =>
        rows.map((l, i) => (i === index ? { ...l, [key]: value } : l)),
      ),
    );
  }
  if (!can("invoices.create"))
    return <Notice>اجازه ثبت فاکتور را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title={
          replacement ? `ثبت فاکتور جایگزین سند ${replacement}` : "ثبت فاکتور"
        }
        description="ابتدا پیش‌نمایش قیمت را بررسی کنید؛ ثبت نهایی بدهی مشتری را تغییر می‌دهد."
      />
      <FinanceLinks customerId={customer} />
      {error && <Notice>{error}</Notice>}
      {posting.feedback}
      <form className="card form-card" onSubmit={(e) => void calculate(e)}>
        <fieldset
          className="finance-fieldset"
          disabled={posting.locked || previewing}
        >
          <CustomerPicker
            value={customer}
            onChange={(v) => edit(() => setCustomer(v))}
          />
          <div className="form-grid">
            <PersianDatePicker
              label="تاریخ فاکتور (شمسی)"
              value={occurred}
              onChange={(v) => edit(() => setOccurred(v))}
              required
            />
            <label className="field">
              نوع فروش
              <select
                aria-label="نوع فروش"
                value={mode}
                onChange={(e) =>
                  edit(() => {
                    setMode(e.target.value);
                    setCount("1");
                  })
                }
              >
                <option value="Cash">فروش نقدی</option>
                <option value="Weekly">فروش اقساط هفتگی</option>
                <option value="Monthly">فروش اقساط ماهانه</option>
              </select>
            </label>
            {mode !== "Cash" && (
              <Field
                label="تعداد اقساط"
                type="number"
                min={1}
                max={
                  mode === "Weekly"
                    ? limits?.maximumWeeks
                    : limits?.maximumMonths
                }
                step={1}
                required
                value={count}
                onChange={(e) => edit(() => setCount(e.target.value))}
              />
            )}
          </div>
          <section className="inset-section">
            <h2>ردیف‌های فاکتور</h2>
            <SearchField
              source="invoice-products"
              onChoose={(s) => {
                setSearch(s.label);
                if (lines.length < 100)
                  edit(() =>
                    setLines((rows) => [
                      ...rows,
                      {
                        productId: s.id,
                        productName: s.label,
                        quantity: "1",
                        cashPriceOverride: "",
                        percentageOverride: "",
                      },
                    ]),
                  );
              }}
              label="جستجوی محصول فاکتور"
              value={search}
              maxLength={200}
              onChange={(e) => setSearch(e.target.value)}
            />
            <label className="field">
              افزودن محصول
              <select
                aria-label="افزودن محصول"
                value=""
                onChange={(e) => {
                  const p = products.find((p) => p.id === e.target.value);
                  if (p)
                    edit(() =>
                      setLines((rows) => [
                        ...rows,
                        {
                          productId: p.id,
                          productName: p.name,
                          quantity: "1",
                          cashPriceOverride: "",
                          percentageOverride: "",
                        },
                      ]),
                    );
                }}
                disabled={lines.length >= 100}
              >
                <option value="">محصول را انتخاب کنید</option>
                {products.map((p) => (
                  <option key={p.id} value={p.id}>
                    محصول {p.name} ـ {rial(p.cashPrice)} ریال
                  </option>
                ))}
              </select>
            </label>
            {lines.map((l, index) => (
              <section className="finance-line" key={index}>
                <h3>
                  ردیف {(index + 1).toLocaleString("fa-IR")} ـ {l.productName}
                </h3>
                <div className="form-grid">
                  <Field
                    label={`تعداد ردیف ${index + 1}`}
                    type="number"
                    min={1}
                    max={2147483647}
                    step={1}
                    required
                    value={l.quantity}
                    onChange={(e) =>
                      changeLine(index, "quantity", e.target.value)
                    }
                  />
                  <Field
                    money
                    label={`قیمت نقدی موردی ردیف ${index + 1}`}
                    inputMode="numeric"
                    dir="ltr"
                    value={l.cashPriceOverride}
                    onChange={(e) =>
                      changeLine(
                        index,
                        "cashPriceOverride",
                        normalizeDigits(e.target.value),
                      )
                    }
                    hint="خالی: قیمت محصول؛ مقدار موردی نیازمند دلیل است."
                  />
                  {mode !== "Cash" && (
                    <Field
                      label={`درصد موردی ردیف ${index + 1}`}
                      inputMode="decimal"
                      dir="ltr"
                      value={l.percentageOverride}
                      onChange={(e) =>
                        changeLine(
                          index,
                          "percentageOverride",
                          normalizeDigits(e.target.value),
                        )
                      }
                      hint="خالی: درصد مشتری و محصول؛ صفر: بدون افزایش."
                    />
                  )}
                </div>
                <button
                  className="text-button"
                  type="button"
                  onClick={() =>
                    edit(() =>
                      setLines((rows) => rows.filter((_, i) => i !== index)),
                    )
                  }
                >
                  حذف ردیف {index + 1}
                </button>
              </section>
            ))}
          </section>
          <div className="form-grid">
            <label className="field">
              نوع تخفیف
              <select
                aria-label="نوع تخفیف"
                value={discountKind}
                onChange={(e) =>
                  edit(() => {
                    setDiscountKind(e.target.value);
                    setDiscountValue("0");
                  })
                }
              >
                <option value="Amount">تخفیف مبلغ ریالی</option>
                <option value="Percent">تخفیف درصدی</option>
              </select>
            </label>
            <Field
              money={discountKind === "Amount"}
              label="مقدار تخفیف"
              inputMode="decimal"
              dir="ltr"
              required
              value={discountValue}
              onChange={(e) =>
                edit(() => setDiscountValue(normalizeDigits(e.target.value)))
              }
            />
          </div>
          <Field
            label="شرح و دلیل تغییر قیمت یا تخفیف"
            value={reason}
            maxLength={1000}
            onChange={(e) => edit(() => setReason(e.target.value))}
          />
          <p className="ledger-note">
            تاریخ آینده مجاز نیست. فروش نقدی به‌تنهایی واریزی ثبت نمی‌کند؛
            دریافت وجه را جداگانه ثبت کنید. برنامه سررسید اقساط در مرحله مدیریت
            اقساط اضافه می‌شود.
          </p>
          <button className="secondary">
            {previewing ? "در حال محاسبه…" : "محاسبه و پیش‌نمایش فاکتور"}
          </button>
        </fieldset>
        {preview && (
          <section className="inset-section">
            <h2>پیش‌نمایش قیمت نهایی</h2>
            <div className="table-scroll">
              <table dir="rtl">
                <thead>
                  <tr>
                    <th>محصول</th>
                    <th>تعداد</th>
                    <th>قیمت نقدی واحد</th>
                    <th>درصد</th>
                    <th>قیمت فروش واحد</th>
                    <th>جمع ردیف</th>
                  </tr>
                </thead>
                <tbody>
                  {preview.snapshot.lines.map((l, i) => (
                    <tr key={i}>
                      <td>{l.productName}</td>
                      <td>{l.quantity.toLocaleString("fa-IR")}</td>
                      <td>{rial(l.cashPrice)} ریال</td>
                      <td>{l.percentage}</td>
                      <td>{rial(l.unitPrice)} ریال</td>
                      <td>{rial(l.total)} ریال</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <p>جمع قبل از تخفیف: {rial(preview.snapshot.subtotal)} ریال</p>
            <p>تخفیف: {rial(preview.snapshot.discount)} ریال</p>
            <p className="finance-total">
              مبلغ نهایی فاکتور: {rial(preview.snapshot.total)} ریال
            </p>
            <button
              className="primary"
              type="button"
              disabled={posting.locked || previewing}
              onClick={() => {
                try {
                  void posting.post(payload());
                } catch (e) {
                  setError(message(e));
                }
              }}
            >
              ثبت نهایی فاکتور
            </button>
          </section>
        )}
      </form>
    </>
  );
}
export function NewPayment() {
  const can = useAccess();
  const [params] = useSearchParams();
  const replacement = params.get("replaces");
  const [operation] = useState(() => crypto.randomUUID());
  const [customer, setCustomer] = useState(params.get("customerId") ?? "");
  const [occurred, setOccurred] = useState(today);
  const [amount, setAmount] = useState("");
  const [invoice, setInvoice] = useState(params.get("invoiceId") ?? "");
  const [plans, setPlans] = useState<import("./ReturnsInstallments").Plan[]>(
    [],
  );
  const [planId, setPlanId] = useState("");
  const [dueId, setDueId] = useState("");
  useEffect(() => {
    setPlanId("");
    setDueId("");
    setPlans([]);
    if (customer)
      api
        .get<import("./ReturnsInstallments").Plan[]>(
          `/finance/customers/${customer}/${can("customer-accounts.view") ? "installment-plans" : "payment-plans"}`,
        )
        .then(setPlans)
        .catch((e) => setError(message(e)));
  }, [customer]);
  const [invoices, setInvoices] = useState<
    { id: string; outstanding: string }[]
  >([]);
  const [invoicePage, setInvoicePage] = useState(1);
  const [invoiceTotal, setInvoiceTotal] = useState(0);
  const [method, setMethod] = useState("نقدی");
  const [reference, setReference] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const posting = usePosting("/finance/payments");
  useEffect(() => {
    if (!customer || !can("customer-accounts.view")) {
      setInvoices([]);
      return;
    }
    let active = true;
    api
      .get<{
        items: { id: string; outstanding: string }[];
        totalCount: number;
      }>(`/finance/customers/${customer}/invoices?page=${invoicePage}`)
      .then((d) => {
        if (active) {
          setInvoices(d.items);
          setInvoiceTotal(d.totalCount);
        }
      })
      .catch((e) => {
        if (active) setError(message(e));
      });
    return () => {
      active = false;
    };
  }, [customer, invoicePage]);
  useEffect(() => {
    if (replacement)
      api
        .get<Document>(`/finance/documents/${replacement}`)
        .then((d) => {
          if (d.kind !== "Payment" || !d.reversedById)
            throw new Error(
              "سند جایگزین باید مربوط به واریزی برگشت‌خورده باشد.",
            );
          setCustomer(d.customerId);
          setAmount(d.amount);
          setMethod(d.snapshot.method);
          setReference(d.snapshot.reference);
          setInvoice(d.snapshot.invoiceId ?? "");
        })
        .catch((e) => setError(message(e)));
  }, [replacement]);
  async function save(e: FormEvent) {
    e.preventDefault();
    setError("");
    const instant = startOfPersianDayUtc(occurred);
    if (!instant) {
      setError("تاریخ شمسی معتبر وارد کنید.");
      return;
    }
    await posting.post({
      operationId: operation,
      customerId: customer,
      occurredAtUtc: instant,
      amount,
      invoiceId: invoice || null,
      installmentPlanId: planId || null,
      installmentDueId: dueId || null,
      method,
      reference,
      reason,
      replacesDocumentId: replacement ?? null,
    });
  }
  if (!can("payments.record"))
    return <Notice>اجازه ثبت واریزی را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title={
          replacement ? `ثبت واریزی جایگزین سند ${replacement}` : "ثبت واریزی"
        }
        description="مبلغ کامل به حساب مشتری اضافه می‌شود؛ تخصیص به فاکتور اختیاری است."
      />
      <FinanceLinks customerId={customer} />
      {error && <Notice>{error}</Notice>}
      {posting.feedback}
      <form className="card form-card" onSubmit={(e) => void save(e)}>
        <fieldset className="finance-fieldset" disabled={posting.locked}>
          <CustomerPicker
            value={customer}
            onChange={(v) => {
              setCustomer(v);
              setInvoice("");
              setInvoicePage(1);
            }}
          />
          <div className="form-grid">
            <PersianDatePicker
              label="تاریخ واریزی (شمسی)"
              value={occurred}
              onChange={setOccurred}
              required
            />
            <Field
              money
              label="مبلغ واریزی به ریال"
              inputMode="numeric"
              dir="ltr"
              required
              value={amount}
              onChange={(e) => setAmount(normalizeDigits(e.target.value))}
            />
            <label className="field">
              روش دریافت وجه
              <select
                aria-label="روش دریافت وجه"
                value={method}
                onChange={(e) => setMethod(e.target.value)}
              >
                {["نقدی", "کارت به کارت", "انتقال بانکی", "سایر"].map((m) => (
                  <option key={m}>{m}</option>
                ))}
              </select>
            </label>
            <Field
              label="شماره پیگیری یا مرجع"
              maxLength={200}
              value={reference}
              onChange={(e) => setReference(e.target.value)}
            />
          </div>
          {can("customer-accounts.view") ? (
            <>
              <label className="field">
                مقصد واریزی
                <select
                  aria-label="مقصد واریزی"
                  value={invoice}
                  onChange={(e) => setInvoice(e.target.value)}
                >
                  <option value="">حساب کلی مشتری؛ بدون تخصیص به فاکتور</option>
                  {invoice && !invoices.some((i) => i.id === invoice) && (
                    <option value={invoice}>فاکتور شماره {invoice}</option>
                  )}
                  {invoices.map((i) => (
                    <option key={i.id} value={i.id}>
                      فاکتور شماره {i.id} ـ مانده تخصیص {rial(i.outstanding)}{" "}
                      ریال
                    </option>
                  ))}
                </select>
              </label>
              {invoiceTotal > 25 && (
                <div className="pagination">
                  <button
                    type="button"
                    className="secondary"
                    disabled={invoicePage === 1}
                    onClick={() => setInvoicePage((p) => p - 1)}
                  >
                    فاکتورهای جدیدتر
                  </button>
                  <button
                    type="button"
                    className="secondary"
                    disabled={invoicePage * 25 >= invoiceTotal}
                    onClick={() => setInvoicePage((p) => p + 1)}
                  >
                    فاکتورهای قدیمی‌تر
                  </button>
                </div>
              )}
            </>
          ) : (
            <p>
              واریزی در حساب کلی یا برنامه اقساط انتخاب‌شده ثبت می‌شود؛ مشاهده
              مبالغ فاکتورها نیازمند مجوز مشاهده حساب است.
            </p>
          )}
          {plans.some(
            (p) =>
              !p.cancelled &&
              (!can("customer-accounts.view") ||
                (p.invoiceId ?? "") === invoice),
          ) && (
            <>
              <label className="field">
                برنامه اقساط
                <select
                  aria-label="برنامه اقساط"
                  value={planId}
                  onChange={(e) => {
                    setPlanId(e.target.value);
                    if (!can("customer-accounts.view"))
                      setInvoice(
                        plans.find((p) => p.id === e.target.value)?.invoiceId ??
                          "",
                      );
                    setDueId("");
                  }}
                  required
                >
                  <option value="">برنامه اقساط را انتخاب کنید</option>
                  {plans
                    .filter(
                      (p) =>
                        !p.cancelled &&
                        (!can("customer-accounts.view") ||
                          (p.invoiceId ?? "") === invoice),
                    )
                    .map((p) => (
                      <option key={p.id} value={p.id}>
                        {p.invoiceId
                          ? `اقساط فاکتور ${p.invoiceId}`
                          : "اقساط حساب کلی"}
                      </option>
                    ))}
                </select>
              </label>
              {planId && (
                <label className="field">
                  تخصیص قسط
                  <select
                    aria-label="تخصیص قسط"
                    value={dueId}
                    onChange={(e) => setDueId(e.target.value)}
                  >
                    <option value="">تخصیص خودکار به قدیمی‌ترین سررسید</option>
                    {plans
                      .find((p) => p.id === planId)
                      ?.dues.filter((d) => d.remaining !== "0")
                      .map((d) => (
                        <option key={d.id} value={d.id}>
                          قسط {d.number}
                          {d.remaining !== undefined
                            ? `؛ مانده ${rial(d.remaining)} ریال`
                            : ""}
                        </option>
                      ))}
                  </select>
                </label>
              )}
            </>
          )}
          <p className="ledger-note">
            تخصیص از مانده فاکتور بیشتر نمی‌شود؛ مبلغ اضافه در حساب مشتری باقی
            می‌ماند. واریزی حساب کلی به فاکتورها تخصیص خودکار ندارد.
          </p>
          <Field
            label="شرح واریزی"
            value={reason}
            maxLength={1000}
            onChange={(e) => setReason(e.target.value)}
          />
          <button className="primary">ثبت نهایی واریزی</button>
        </fieldset>
      </form>
    </>
  );
}
export function NewAdjustment() {
  const can = useAccess();
  const [params] = useSearchParams();
  const replacement = params.get("replaces");
  const [operation] = useState(() => crypto.randomUUID());
  const [customer, setCustomer] = useState(params.get("customerId") ?? "");
  const [occurred, setOccurred] = useState(today);
  const [direction, setDirection] = useState("credit");
  const [amount, setAmount] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const posting = usePosting("/finance/adjustments");
  useEffect(() => {
    if (replacement)
      api
        .get<Document>(`/finance/documents/${replacement}`)
        .then((d) => {
          if (d.kind !== "Adjustment" || !d.reversedById)
            throw new Error("سند باید اصلاحیه برگشت‌خورده باشد.");
          setCustomer(d.customerId);
          setDirection(d.amount.startsWith("-") ? "debit" : "credit");
          setAmount(d.amount.replace(/^-/, ""));
        })
        .catch((e) => setError(message(e)));
  }, [replacement]);
  async function save(e: FormEvent) {
    e.preventDefault();
    setError("");
    const instant = startOfPersianDayUtc(occurred);
    if (!instant) {
      setError("تاریخ شمسی معتبر وارد کنید.");
      return;
    }
    if (!/^[0-9]+$/.test(amount)) {
      setError("مبلغ مثبت ریالی وارد کنید.");
      return;
    }
    await posting.post({
      operationId: operation,
      customerId: customer,
      occurredAtUtc: instant,
      signedAmount: (direction === "debit" ? "-" : "") + amount,
      reason,
      replacesDocumentId: replacement ?? null,
    });
  }
  if (!can("transactions.correct"))
    return <Notice>اجازه ثبت اصلاحیه را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title="ثبت اصلاحیه حساب"
        description="اصلاحیه یک ثبت جدید است؛ مانده اول دوره و سوابق قبلی تغییر نمی‌کنند."
      />
      <FinanceLinks customerId={customer} />
      {error && <Notice>{error}</Notice>}
      {posting.feedback}
      <form className="card form-card" onSubmit={(e) => void save(e)}>
        <fieldset className="finance-fieldset" disabled={posting.locked}>
          <CustomerPicker value={customer} onChange={setCustomer} />
          <div className="form-grid">
            <PersianDatePicker
              label="تاریخ اصلاحیه (شمسی)"
              value={occurred}
              onChange={setOccurred}
              required
            />
            <label className="field">
              اثر اصلاحیه
              <select
                aria-label="اثر اصلاحیه"
                value={direction}
                onChange={(e) => setDirection(e.target.value)}
              >
                <option value="credit">افزایش اعتبار یا کاهش بدهی</option>
                <option value="debit">افزایش بدهی یا کاهش اعتبار</option>
              </select>
            </label>
            <Field
              money
              label="مبلغ اصلاحیه به ریال"
              inputMode="numeric"
              dir="ltr"
              required
              value={amount}
              onChange={(e) => setAmount(normalizeDigits(e.target.value))}
            />
          </div>
          <Field
            label="دلیل اصلاحیه"
            required
            value={reason}
            maxLength={1000}
            onChange={(e) => setReason(e.target.value)}
          />
          {replacement && <p>این ثبت جایگزین سند شماره {replacement} است.</p>}
          <button className="primary">ثبت نهایی اصلاحیه</button>
        </fieldset>
      </form>
    </>
  );
}
export function Documents({ own = false }: { own?: boolean }) {
  const { customerId } = useParams();
  const { user } = useSession();
  const can = useAccess();
  const [data, setData] = useState<Page>();
  const [page, setPage] = useState(1);
  const [kind, setKind] = useState("");
  const [from, setFrom] = useState("");
  const [until, setUntil] = useState("");
  const [filter, setFilter] = useState("");
  const [error, setError] = useState("");
  const permitted = own
    ? user!.roles.includes("Customer")
    : can("customer-accounts.view");
  const endpoint = own
    ? "/my/documents"
    : `/finance/customers/${customerId}/documents`;
  useEffect(() => {
    if (!permitted) return;
    let active = true;
    setData(undefined);
    setError("");
    api
      .get<Page>(`${endpoint}?page=${page}${filter}`)
      .then((d) => {
        if (active) setData(d);
      })
      .catch((e) => {
        if (active) setError(message(e));
      });
    return () => {
      active = false;
    };
  }, [endpoint, page, filter, permitted]);
  function apply(e: FormEvent) {
    e.preventDefault();
    const start = from ? startOfPersianDayUtc(from) : null;
    const end = until ? startOfPersianDayUtc(until, true) : null;
    if ((from && !start) || (until && !end) || (start && end && start >= end)) {
      setError("بازه تاریخ شمسی معتبر نیست.");
      return;
    }
    const q = new URLSearchParams();
    if (kind) q.set("kind", kind);
    if (start) q.set("fromUtc", start);
    if (end) q.set("untilUtc", end);
    setPage(1);
    setFilter(q.size ? "&" + q : "");
    setError("");
  }
  if (!permitted) return <Notice>اجازه مشاهده اسناد مالی را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title={
          own
            ? "فاکتورها و اسناد حساب من"
            : `اسناد مالی مشتری شماره ${customerId}`
        }
        description="تاریخ وقوع با زمان ثبت سند جداست؛ اسناد برگشتی نیز برای حفظ سابقه نمایش داده می‌شوند."
      />
      {!own && (
        <>
          <FinanceLinks customerId={customerId} />
          <Link className="secondary" to={`/customers/${customerId}`}>
            مشاهده گردش حساب مشتری
          </Link>
        </>
      )}
      {error && <Notice>{error}</Notice>}
      <section className="card">
        <form className="statement-filters" onSubmit={apply}>
          <PersianDatePicker
            label="از تاریخ سند (شمسی)"
            value={from}
            onChange={setFrom}
          />
          <PersianDatePicker
            label="تا تاریخ سند (شمسی، شامل این روز)"
            value={until}
            onChange={setUntil}
          />
          <label className="field">
            نوع سند
            <select
              aria-label="نوع سند"
              value={kind}
              onChange={(e) => setKind(e.target.value)}
            >
              <option value="">همه اسناد</option>
              {["Invoice", "Payment", "Return", "Adjustment", "Reversal"].map(
                (k) => (
                  <option value={k} key={k}>
                    {label(k)}
                  </option>
                ),
              )}
            </select>
          </label>
          <button className="secondary">اعمال فیلتر</button>
        </form>
        {!data && !error && <Busy />}
        {data && (
          <>
            <div className="table-scroll">
              <table dir="rtl">
                <thead>
                  <tr>
                    <th>سند</th>
                    <th>تاریخ وقوع</th>
                    <th>زمان ثبت</th>
                    <th>مبلغ به ریال</th>
                    <th>وضعیت</th>
                    <th>جزئیات</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((d) => (
                    <tr key={d.id}>
                      <td>
                        {label(d.kind)} شماره {d.id}
                      </td>
                      <td>{date(d.occurredAtUtc)}</td>
                      <td>{date(d.recordedAtUtc)}</td>
                      <td>
                        {d.amount.startsWith("-")
                          ? "افزایش بدهی "
                          : "افزایش اعتبار "}
                        {rial(d.amount.replace(/^-/, ""))}
                      </td>
                      <td>{d.reversedById ? "برگشت‌شده" : "ثبت‌شده"}</td>
                      <td>
                        <Link
                          className="secondary"
                          to={`${own ? "/my/documents" : "/finance/documents"}/${d.id}`}
                        >
                          مشاهده سند
                        </Link>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {!data.items.length && (
              <p className="empty">سندی برای نمایش پیدا نشد.</p>
            )}
            <div className="pagination">
              <button
                className="secondary"
                disabled={page === 1}
                onClick={() => setPage((p) => p - 1)}
              >
                صفحه قبل
              </button>
              <span>صفحه {page.toLocaleString("fa-IR")}</span>
              <button
                className="secondary"
                disabled={page * data.pageSize >= data.totalCount}
                onClick={() => setPage((p) => p + 1)}
              >
                صفحه بعد
              </button>
            </div>
          </>
        )}
      </section>
    </>
  );
}
export function DocumentDetail({ own = false }: { own?: boolean }) {
  const { documentId } = useParams();
  const { user } = useSession();
  const can = useAccess();
  const [doc, setDoc] = useState<Document>();
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  const [occurred, setOccurred] = useState(today);
  const [reason, setReason] = useState("");
  const [operation] = useState(() => crypto.randomUUID());
  const posting = usePosting("/finance/reversals");
  const permitted = own
    ? user!.roles.includes("Customer")
    : can("customer-accounts.view");
  useEffect(() => {
    if (!permitted) return;
    let active = true;
    setError("");
    api
      .get<Document>(
        `${own ? "/my/documents" : "/finance/documents"}/${documentId}`,
      )
      .then((d) => {
        if (active) setDoc(d);
      })
      .catch((e) => {
        if (active) setError(message(e));
      });
    return () => {
      active = false;
    };
  }, [documentId, revision, permitted, own]);
  useEffect(() => {
    if (posting.result) setRevision((r) => r + 1);
  }, [posting.result]);
  async function reverse(e: FormEvent) {
    e.preventDefault();
    const instant = startOfPersianDayUtc(occurred);
    if (!instant) {
      setError("تاریخ شمسی معتبر وارد کنید.");
      return;
    }
    await posting.post({
      operationId: operation,
      customerId: doc!.customerId,
      documentId: doc!.id,
      occurredAtUtc: instant,
      reason,
    });
  }
  if (!permitted) return <Notice>اجازه مشاهده این سند را ندارید.</Notice>;
  const base = own ? "/my/documents" : "/finance/documents";
  return (
    <>
      <SectionTitle
        title={doc ? `${label(doc.kind)} شماره ${doc.id}` : "جزئیات سند مالی"}
        description="اصل سند و سابقه ارتباطات مالی حفظ می‌شوند."
      />
      {error && <Notice>{error}</Notice>}
      {!doc && !error && <Busy />}
      {doc && (
        <>
          <Link
            className="secondary"
            to={own ? "/my/documents" : `/finance/customers/${doc.customerId}`}
          >
            بازگشت به اسناد مشتری
          </Link>
          {!own && doc.kind === "Invoice" && !doc.reversedById && (
            <nav className="catalog-navigation">
              {can("returns.manage") && (
                <Link
                  className="secondary"
                  to={`/finance/returns/new?invoiceId=${doc.id}`}
                >
                  ثبت مرجوعی این فاکتور
                </Link>
              )}
              {can("installments.manage") && (
                <Link
                  className="secondary"
                  to={`/finance/installments?customerId=${doc.customerId}&invoiceId=${doc.id}`}
                >
                  تنظیم اقساط این فاکتور
                </Link>
              )}
            </nav>
          )}
          {doc.kind === "Return" && (
            <section className="card">
              <p>مرجوعی فاکتور شماره {doc.snapshot.invoiceId}</p>
              {doc.snapshot.lines.map((l: any) => (
                <p key={l.lineIndex}>
                  محصول {l.productName}؛ تعداد {l.quantity}؛ مبلغ{" "}
                  {rial(l.amount)} ریال
                </p>
              ))}
            </section>
          )}
          <section className="card finance-document">
            <dl className="details-grid">
              <div>
                <dt>تاریخ وقوع</dt>
                <dd>{date(doc.occurredAtUtc)}</dd>
              </div>
              <div>
                <dt>زمان ثبت</dt>
                <dd>{date(doc.recordedAtUtc)}</dd>
              </div>
              <div>
                <dt>اثر سند بر حساب</dt>
                <dd>
                  {doc.amount.startsWith("-") ? "افزایش بدهی" : "افزایش اعتبار"}{" "}
                  {rial(doc.amount.replace(/^-/, ""))} ریال
                </dd>
              </div>
              <div>
                <dt>مانده پس از ثبت این سند</dt>
                <dd>{rial(doc.balanceAfter)} ریال</dd>
              </div>
              <div>
                <dt>شرح و دلیل</dt>
                <dd>{doc.reason || "شرح ثبت نشده"}</dd>
              </div>
              <div>
                <dt>وضعیت</dt>
                <dd>{doc.reversedById ? "برگشت‌شده" : "ثبت‌شده"}</dd>
              </div>
            </dl>
            {doc.reversedById && (
              <p>
                سند برگشت:{" "}
                <Link to={`${base}/${doc.reversedById}`}>
                  مشاهده سند شماره {doc.reversedById}
                </Link>
              </p>
            )}
            {doc.reversesDocumentId && (
              <p>
                سند اصلی:{" "}
                <Link to={`${base}/${doc.reversesDocumentId}`}>
                  مشاهده سند شماره {doc.reversesDocumentId}
                </Link>
              </p>
            )}
            {doc.replacesDocumentId && (
              <p>
                این سند جایگزین{" "}
                <Link to={`${base}/${doc.replacesDocumentId}`}>
                  سند شماره {doc.replacesDocumentId}
                </Link>{" "}
                است.
              </p>
            )}
            {doc.replacedById && (
              <p>
                سند جایگزین:{" "}
                <Link to={`${base}/${doc.replacedById}`}>
                  مشاهده سند شماره {doc.replacedById}
                </Link>
              </p>
            )}
            {doc.kind === "Invoice" && <InvoiceContent doc={doc} />}
            {doc.kind === "Payment" && (
              <>
                <p>روش دریافت: {doc.snapshot.method}</p>
                <p>شماره پیگیری: {doc.snapshot.reference || "ثبت نشده"}</p>
                <p>
                  مبلغ تخصیص‌نیافته فعلی: {rial(doc.paymentUnallocated ?? "0")}{" "}
                  ریال
                </p>
              </>
            )}
            {!!doc.allocations.length && (
              <section className="inset-section">
                <h2>سابقه تخصیص واریزی‌ها</h2>
                <div className="table-scroll">
                  <table dir="rtl">
                    <thead>
                      <tr>
                        <th>فاکتور</th>
                        <th>واریزی</th>
                        <th>مبلغ به ریال</th>
                        <th>وضعیت تخصیص</th>
                      </tr>
                    </thead>
                    <tbody>
                      {doc.allocations.map((a) => (
                        <tr key={a.id}>
                          <td>
                            <Link to={`${base}/${a.invoiceId}`}>
                              فاکتور شماره {a.invoiceId}
                            </Link>
                          </td>
                          <td>
                            <Link to={`${base}/${a.paymentId}`}>
                              واریزی شماره {a.paymentId}
                            </Link>
                          </td>
                          <td>{rial(a.amount)}</td>
                          <td>
                            {a.releasedById ? (
                              <Link to={`${base}/${a.releasedById}`}>
                                آزادشده با سند {a.releasedById}
                              </Link>
                            ) : (
                              "تخصیص فعال"
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </section>
            )}
            {!own &&
              doc.kind === "Invoice" &&
              !doc.reversedById &&
              can("payments.record") && (
                <Link
                  className="primary"
                  to={`/finance/payments/new?customerId=${doc.customerId}&invoiceId=${doc.id}`}
                >
                  ثبت واریزی برای این فاکتور
                </Link>
              )}
            {!own &&
              doc.reversedById &&
              !doc.replacedById &&
              doc.kind !== "Return" &&
              can("transactions.correct") &&
              can(
                doc.kind === "Invoice"
                  ? "invoices.create"
                  : doc.kind === "Payment"
                    ? "payments.record"
                    : "transactions.correct",
              ) && (
                <Link
                  className="primary"
                  to={`/finance/${doc.kind === "Invoice" ? "invoices" : doc.kind === "Payment" ? "payments" : "adjustments"}/new?customerId=${doc.customerId}&replaces=${doc.id}`}
                >
                  ثبت سند جایگزین
                </Link>
              )}
          </section>
          {!own &&
            can("transactions.correct") &&
            doc.kind !== "Reversal" &&
            !doc.reversedById && (
              <section className="card form-card">
                <h2>برگشت سند با حفظ سابقه</h2>
                <p>
                  اثر سند اصلی با یک ثبت معکوس خنثی و تخصیص‌های مرتبط آزاد
                  می‌شوند. برگشت فاکتور، خود واریزی‌ها را حذف یا برگشت نمی‌زند.
                </p>
                {posting.feedback}
                <form onSubmit={(e) => void reverse(e)}>
                  <fieldset
                    className="finance-fieldset"
                    disabled={posting.locked}
                  >
                    <PersianDatePicker
                      label="تاریخ برگشت سند (شمسی)"
                      value={occurred}
                      onChange={setOccurred}
                      required
                    />
                    <Field
                      label="دلیل برگشت سند"
                      required
                      maxLength={1000}
                      value={reason}
                      onChange={(e) => setReason(e.target.value)}
                    />
                    <button className="danger">ثبت برگشت سند</button>
                  </fieldset>
                </form>
              </section>
            )}
        </>
      )}
    </>
  );
}
function InvoiceContent({ doc }: { doc: Document }) {
  const inv = doc.snapshot.invoice;
  return (
    <section className="inset-section">
      <h2>مشخصات فاکتور ثبت‌شده</h2>
      <p>خریدار: {doc.snapshot.customer?.name ?? "نام ثبت نشده"}</p>
      <p>شماره همراه خریدار: {doc.snapshot.customer?.mobile ?? "ثبت نشده"}</p>
      {doc.snapshot.customer?.address && (
        <p>نشانی خریدار: {doc.snapshot.customer.address}</p>
      )}
      <p>
        نوع فروش:{" "}
        {inv.mode === "Cash"
          ? "نقدی"
          : inv.mode === "Weekly"
            ? "اقساط هفتگی"
            : "اقساط ماهانه"}
        ؛ تعداد اقساط: {inv.count.toLocaleString("fa-IR")}
      </p>
      <div className="table-scroll">
        <table dir="rtl">
          <thead>
            <tr>
              <th>محصول</th>
              <th>تعداد</th>
              <th>قیمت نقدی واحد</th>
              <th>درصد اعمال‌شده</th>
              <th>قیمت فروش واحد</th>
              <th>جمع ردیف</th>
            </tr>
          </thead>
          <tbody>
            {inv.lines.map((l: any, i: number) => (
              <tr key={i}>
                <td>{l.productName}</td>
                <td>{l.quantity.toLocaleString("fa-IR")}</td>
                <td>{rial(l.cashPrice)} ریال</td>
                <td>{l.percentage}</td>
                <td>{rial(l.unitPrice)} ریال</td>
                <td>{rial(l.total)} ریال</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p>جمع قبل از تخفیف: {rial(inv.subtotal)} ریال</p>
      <p>تخفیف: {rial(inv.discount)} ریال</p>
      <p className="finance-total">مبلغ نهایی فاکتور: {rial(inv.total)} ریال</p>
      <p>
        مانده تخصیص به این فاکتور: {rial(doc.invoiceOutstanding ?? "0")} ریال
      </p>
      <p className="ledger-note">
        مانده تخصیص فاکتور با مانده کل حساب متفاوت است؛ واریزی کلی و اصلاحیه
        حساب به فاکتور تخصیص خودکار ندارند.
      </p>
    </section>
  );
}
