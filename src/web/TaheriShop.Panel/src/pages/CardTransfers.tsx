import { useEffect, useRef, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { ApiError, api, message } from "../api";
import { useSession } from "../session";
import { Field, Notice, SectionTitle, date } from "../ui";
import { MoneyInput } from "../components/MoneyInput";
import { PersianDatePicker } from "../components/PersianDatePicker";
import {
  businessTimeZone,
  dayText,
  persianDay,
  startOfPersianDayUtc,
} from "../persianDate";
import { rial } from "./Customers";
import type { Plan } from "./ReturnsInstallments";

type Card = {
  id: string;
  number: string;
  holder: string;
  bank: string;
  isActive?: boolean;
  version?: string;
};
type Receipt = {
  id: string;
  amount: string;
  customerName: string;
  target: string;
  invoiceId?: string;
  dueId?: string;
  destinationNumber: string;
  destinationHolder: string;
  destinationBank: string;
  occurredAtUtc: string;
  submittedAtUtc: string;
  reference: string;
  notes: string;
  status: string;
  reviewReason?: string;
  reviewedAtUtc?: string;
  documentId?: string;
  imageUrl: string;
};
const cardText = (n: string) => n.replace(/(.{4})(?=.)/g, "$1 ");
const labels: Record<string, string> = {
  Pending: "در انتظار بررسی؛ هنوز در حساب ثبت نشده",
  Approved: "تأییدشده و ثبت‌شده در حساب",
  Rejected: "ردشده؛ مبلغی در حساب ثبت نشده",
};

export function ReceivingCards() {
  const { user } = useSession();
  const [cards, setCards] = useState<Card[]>([]);
  const [editing, setEditing] = useState<Card | null>(null);
  const [number, setNumber] = useState("");
  const [holder, setHolder] = useState("");
  const [bank, setBank] = useState("");
  const [active, setActive] = useState(true);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const allowed = user?.roles.includes("SuperAdmin");
  async function load() {
    setCards(await api.get<Card[]>("/admin/receiving-cards"));
  }
  useEffect(() => {
    if (allowed) void load().catch((e) => setError(message(e)));
  }, [allowed]);
  function edit(card: Card | null) {
    setEditing(card);
    setNumber(card?.number ?? "");
    setHolder(card?.holder ?? "");
    setBank(card?.bank ?? "");
    setActive(card?.isActive ?? true);
  }
  async function save(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      await api.send(
        `/admin/receiving-cards${editing ? `/${editing.id}` : ""}`,
        {
          number,
          holder,
          bank,
          isActive: active,
          version: editing?.version ?? null,
        },
        editing ? "PUT" : "POST",
      );
      edit(null);
      await load();
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  if (!allowed)
    return <Notice>مدیریت کارت‌های مقصد فقط برای مدیر کل است.</Notice>;
  return (
    <>
      <SectionTitle
        title="کارت‌های مقصد واریز"
        description="فقط شماره کارت، نام صاحب حساب و نام بانک را ثبت کنید. اطلاعات محرمانه کارت لازم نیست."
      />
      {error && <Notice>{error}</Notice>}
      <form className="card" onSubmit={save}>
        <fieldset className="finance-fieldset" disabled={busy}>
          <h2>{editing ? "ویرایش کارت مقصد" : "معرفی کارت مقصد"}</h2>
          <Field
            label="شماره کارت مقصد"
            required
            value={number}
            maxLength={24}
            dir="ltr"
            inputMode="numeric"
            onChange={(e) => setNumber(e.target.value)}
          />
          <Field
            label="نام صاحب حساب"
            required
            maxLength={200}
            value={holder}
            onChange={(e) => setHolder(e.target.value)}
          />
          <Field
            label="نام بانک"
            required
            maxLength={100}
            value={bank}
            onChange={(e) => setBank(e.target.value)}
          />
          <label>
            <input
              type="checkbox"
              checked={active}
              onChange={(e) => setActive(e.target.checked)}
            />{" "}
            نمایش کارت به مشتریان
          </label>
          <button className="primary">ذخیره کارت</button>
          {editing && (
            <button
              type="button"
              className="secondary"
              onClick={() => edit(null)}
            >
              انصراف از ویرایش
            </button>
          )}
        </fieldset>
      </form>
      {cards.map((card) => (
        <section className="card" key={card.id}>
          <h2>بانک {card.bank}</h2>
          <p>صاحب حساب: {card.holder}</p>
          <p>
            شماره کارت: <bdi dir="ltr">{cardText(card.number)}</bdi>
          </p>
          <p>
            وضعیت:{" "}
            {card.isActive
              ? "نمایش به مشتریان"
              : "غیرفعال؛ سوابق قبلی محفوظ است"}
          </p>
          <button disabled={busy} onClick={() => edit(card)}>
            ویرایش کارت
          </button>
        </section>
      ))}
    </>
  );
}

export function CardTransferPanel({ own = true }: { own?: boolean }) {
  const { user } = useSession();
  const allowed = own
    ? user?.roles.includes("Customer")
    : user?.permissions.includes("card-receipts.review");
  const [cards, setCards] = useState<Card[]>([]);
  const [receipts, setReceipts] = useState<Receipt[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [filter, setFilter] = useState(own ? "" : "Pending");
  const [invoices, setInvoices] = useState<
    { id: string; outstanding: string }[]
  >([]);
  const [invoicePage, setInvoicePage] = useState(1);
  const [invoiceTotal, setInvoiceTotal] = useState(0);
  const [plans, setPlans] = useState<Plan[]>([]);
  const [cardId, setCardId] = useState("");
  const [amount, setAmount] = useState("");
  const [reference, setReference] = useState("");
  const [notes, setNotes] = useState("");
  const [target, setTarget] = useState("Account");
  const [invoiceId, setInvoiceId] = useState("");
  const [dueId, setDueId] = useState("");
  const [occurred, setOccurred] = useState(() =>
    dayText(persianDay(new Date(), businessTimeZone)),
  );
  const [file, setFile] = useState<File | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [busy, setBusy] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const pending = useRef<FormData | null>(null);
  const [reasons, setReasons] = useState<Record<string, string>>({});
  const [confirmed, setConfirmed] = useState<Record<string, boolean>>({});
  async function load() {
    const result = await api.get<{ items: Receipt[]; totalCount: number }>(
      `${own ? "/my" : "/finance"}/card-receipts?page=${page}${filter ? `&status=${filter}` : ""}`,
    );
    setReceipts(result.items);
    setTotal(result.totalCount);
    if (own) {
      const [c, i, p] = await Promise.all([
        api.get<Card[]>("/my/receiving-cards"),
        api.get<{
          items: { id: string; outstanding: string }[];
          totalCount: number;
        }>(`/my/online-invoices?page=${invoicePage}`),
        api.get<Plan[]>("/my/installment-plans"),
      ]);
      setCards(c);
      setInvoices(i.items);
      setInvoiceTotal(i.totalCount);
      setPlans(p);
    }
  }
  useEffect(() => {
    if (allowed) void load().catch((e) => setError(message(e)));
  }, [allowed, own, page, filter, invoicePage]);
  async function submit(e?: FormEvent) {
    e?.preventDefault();
    setError("");
    setSuccess("");
    if (!pending.current) {
      const instant = startOfPersianDayUtc(occurred);
      if (!instant || !file) {
        setError("تاریخ شمسی معتبر و تصویر رسید را وارد کنید.");
        return;
      }
      const data = new FormData();
      data.append(
        "data",
        JSON.stringify({
          operationId: crypto.randomUUID(),
          cardId,
          target,
          amount,
          reference,
          notes,
          occurredAtUtc: instant,
          invoiceId: target === "Invoice" ? invoiceId : null,
          dueId: target === "Installment" ? dueId : null,
        }),
      );
      data.append("file", file);
      pending.current = data;
    }
    setBusy(true);
    try {
      await api.form("/my/card-receipts", pending.current);
      pending.current = null;
      setUncertain(false);
      setAmount("");
      setReference("");
      setNotes("");
      setFile(null);
      if (fileInput.current) fileInput.current.value = "";
      setSuccess(
        "رسید برای بررسی ارسال شد؛ فقط پس از تأیید دریافت وجه توسط مدیر، واریزی در حساب ثبت می‌شود.",
      );
      await load();
    } catch (e) {
      setError(message(e));
      if (e instanceof ApiError && [400, 403, 404, 409].includes(e.status)) {
        pending.current = null;
        setUncertain(false);
      } else setUncertain(true);
    } finally {
      setBusy(false);
    }
  }
  async function review(r: Receipt, approve: boolean) {
    setError("");
    setBusy(true);
    try {
      await api.send(
        `/finance/card-receipts/${r.id}/${approve ? "approve" : "reject"}`,
        {
          confirmedAgainstBank: !!confirmed[r.id],
          reason: reasons[r.id] ?? "",
        },
      );
      setSuccess(
        approve
          ? "رسید تأیید و واریزی در حساب ثبت شد."
          : "رسید رد شد؛ سوابق و دلیل رد محفوظ است.",
      );
      await load();
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  async function copy(card: Card) {
    try {
      await navigator.clipboard.writeText(card.number);
      setSuccess("شماره کارت کپی شد.");
    } catch {
      setError("کپی خودکار انجام نشد؛ شماره کارت را از متن انتخاب و کپی کنید.");
    }
  }
  if (!allowed)
    return <Notice>اجازه دسترسی به رسیدهای کارت‌به‌کارت را ندارید.</Notice>;
  return (
    <section>
      <SectionTitle
        title={own ? "واریز مستقیم و اعلام رسید" : "بررسی رسیدهای کارت‌به‌کارت"}
        description="اعلام رسید، واریزی تأییدشده نیست؛ دریافت واقعی وجه باید بررسی شود."
      />
      {error && <Notice>{error}</Notice>}
      {success && <Notice kind="success">{success}</Notice>}
      {own && (
        <>
          <div className="card">
            <h2>کارت‌های معرفی‌شده فروشگاه</h2>
            {cards.length === 0 && (
              <p>هنوز کارت مقصد فعالی توسط مدیر معرفی نشده است.</p>
            )}
            {cards.map((c) => (
              <section key={c.id}>
                <h3>بانک {c.bank}</h3>
                <p>صاحب حساب: {c.holder}</p>
                <p>
                  شماره کارت: <bdi dir="ltr">{cardText(c.number)}</bdi>
                </p>
                <button
                  type="button"
                  className="secondary"
                  onClick={() => void copy(c)}
                >
                  کپی شماره کارت بانک {c.bank}
                </button>
              </section>
            ))}
          </div>
          {uncertain && (
            <Notice kind="info">
              نتیجه ارسال روشن نیست؛ برای جلوگیری از ارسال دوباره، همان درخواست
              را بررسی کنید.
              <button disabled={busy} onClick={() => void submit()}>
                بررسی همان رسید
              </button>
            </Notice>
          )}
          <form className="card" onSubmit={submit}>
            <fieldset
              className="finance-fieldset"
              disabled={busy || uncertain || cards.length === 0}
            >
              <h2>اعلام واریز کارت‌به‌کارت</h2>
              <p>
                مبلغ اضافه پس از تأیید، به‌عنوان بستانکاری در حساب باقی می‌ماند.
                فقط تصویر رسید همین واریز را بارگذاری کنید.
              </p>
              <label className="field">
                کارت مقصد
                <select
                  required
                  value={cardId}
                  onChange={(e) => setCardId(e.target.value)}
                >
                  <option value="">انتخاب کارت مقصد</option>
                  {cards.map((c) => (
                    <option key={c.id} value={c.id}>
                      بانک {c.bank}؛ {c.holder}؛ {cardText(c.number)}
                    </option>
                  ))}
                </select>
              </label>
              <label className="field">
                مقصد ثبت واریزی
                <select
                  value={target}
                  onChange={(e) => setTarget(e.target.value)}
                >
                  <option value="Account">حساب کلی</option>
                  <option value="Invoice">فاکتور مشخص</option>
                  <option value="Installment">قسط مشخص</option>
                </select>
              </label>
              {target === "Invoice" && (
                <>
                  <label className="field">
                    فاکتور
                    <select
                      required
                      value={invoiceId}
                      onChange={(e) => setInvoiceId(e.target.value)}
                    >
                      <option value="">انتخاب فاکتور</option>
                      {invoices.map((i) => (
                        <option key={i.id} value={i.id}>
                          فاکتور {i.id}؛ مانده {rial(i.outstanding)} ریال
                        </option>
                      ))}
                    </select>
                  </label>
                  <div>
                    <button
                      type="button"
                      disabled={invoicePage === 1}
                      onClick={() => {
                        setInvoiceId("");
                        setInvoicePage((p) => p - 1);
                      }}
                    >
                      فاکتورهای جدیدتر
                    </button>
                    <button
                      type="button"
                      disabled={invoicePage * 25 >= invoiceTotal}
                      onClick={() => {
                        setInvoiceId("");
                        setInvoicePage((p) => p + 1);
                      }}
                    >
                      فاکتورهای قدیمی‌تر
                    </button>
                  </div>
                </>
              )}
              {target === "Installment" && (
                <label className="field">
                  قسط
                  <select
                    required
                    value={dueId}
                    onChange={(e) => setDueId(e.target.value)}
                  >
                    <option value="">انتخاب قسط</option>
                    {plans
                      .filter((p) => !p.cancelled)
                      .flatMap((p) =>
                        p.dues.map((d) => (
                          <option key={d.id} value={d.id}>
                            قسط {d.number}؛{" "}
                            {p.invoiceId ? `فاکتور ${p.invoiceId}` : "حساب کلی"}
                            ؛ {date(d.dueAtUtc)}؛ مانده {rial(d.remaining)} ریال
                          </option>
                        )),
                      )}
                  </select>
                </label>
              )}
              <label className="field">
                مبلغ واریزشده به ریال
                <MoneyInput
                  required
                  inputMode="numeric"
                  value={amount}
                  onChange={(e) => setAmount(e.target.value)}
                />
              </label>
              <PersianDatePicker
                label="تاریخ واریز"
                required
                value={occurred}
                onChange={setOccurred}
              />
              <Field
                label="شماره پیگیری واریز"
                required
                maxLength={100}
                value={reference}
                onChange={(e) => setReference(e.target.value)}
              />
              <label className="field">
                تصویر رسید؛ حداکثر ۵ مگابایت
                <input
                  ref={fileInput}
                  type="file"
                  required
                  accept="image/jpeg,image/png,image/webp"
                  onChange={(e) => setFile(e.target.files?.[0] ?? null)}
                />
              </label>
              <Field
                label="توضیح اختیاری"
                maxLength={1000}
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
              <button className="primary">ارسال رسید برای بررسی</button>
            </fieldset>
          </form>
        </>
      )}
      {!own && (
        <label className="field">
          وضعیت رسید
          <select
            value={filter}
            onChange={(e) => {
              setFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="Pending">در انتظار بررسی</option>
            <option value="Approved">تأییدشده</option>
            <option value="Rejected">ردشده</option>
            <option value="">همه رسیدها</option>
          </select>
        </label>
      )}
      <h2>{own ? "رسیدهای اعلام‌شده من" : "رسیدهای مشتریان"}</h2>
      <button
        type="button"
        className="secondary"
        disabled={busy}
        onClick={() => void load().catch((e) => setError(message(e)))}
      >
        بازخوانی فهرست رسیدها
      </button>
      {receipts.length === 0 && (
        <Notice kind="info">رسیدی در این فهرست ثبت نشده است.</Notice>
      )}
      {receipts.map((r) => (
        <article className="card" key={r.id}>
          <h3>{labels[r.status]}</h3>
          {!own && <p>مشتری: {r.customerName}</p>}
          <p>
            مبلغ: {rial(r.amount)} ریال؛ تاریخ واریز: {date(r.occurredAtUtc)}
          </p>
          <p>
            مقصد:{" "}
            {r.target === "Invoice"
              ? `فاکتور ${r.invoiceId}`
              : r.target === "Installment"
                ? "قسط مشخص"
                : "حساب کلی"}
          </p>
          <p>
            کارت مقصد بانک {r.destinationBank}، به نام {r.destinationHolder}:{" "}
            <bdi dir="ltr">{cardText(r.destinationNumber)}</bdi>
          </p>
          <p>
            شماره پیگیری: <bdi>{r.reference}</bdi>
          </p>
          {r.notes && <p>توضیح مشتری: {r.notes}</p>}
          <a href={r.imageUrl} target="_blank" rel="noreferrer">
            مشاهده تصویر رسید خصوصی
          </a>
          {r.reviewReason && <p>نتیجه بررسی: {r.reviewReason}</p>}
          {r.reviewedAtUtc && <p>زمان بررسی: {date(r.reviewedAtUtc)}</p>}
          {r.documentId && (
            <p>
              <Link
                to={`${own ? "/my" : "/finance"}/documents/${r.documentId}`}
              >
                مشاهده واریزی ثبت‌شده
              </Link>
            </p>
          )}
          {!own && r.status === "Pending" && (
            <div>
              <label>
                <input
                  type="checkbox"
                  checked={!!confirmed[r.id]}
                  onChange={(e) =>
                    setConfirmed((v) => ({ ...v, [r.id]: e.target.checked }))
                  }
                />{" "}
                دریافت واقعی وجه و صحت رسید را در گردش بانکی بررسی کردم و قبلاً
                به‌صورت دستی ثبت نشده است.
              </label>
              <Field
                label="توضیح بررسی؛ برای رد رسید اجباری است"
                maxLength={1000}
                value={reasons[r.id] ?? ""}
                onChange={(e) =>
                  setReasons((v) => ({ ...v, [r.id]: e.target.value }))
                }
              />
              <button
                className="primary"
                disabled={busy || !confirmed[r.id]}
                onClick={() => void review(r, true)}
              >
                تأیید دریافت وجه و ثبت واریزی
              </button>
              <button
                className="secondary"
                disabled={busy || !reasons[r.id]?.trim()}
                onClick={() => void review(r, false)}
              >
                رد رسید با ثبت دلیل
              </button>
            </div>
          )}
        </article>
      ))}
      <nav className="pagination" aria-label="صفحه‌بندی رسیدها">
        <button
          disabled={page === 1 || busy}
          onClick={() => setPage((p) => p - 1)}
        >
          صفحه قبل
        </button>
        <span>صفحه {page}</span>
        <button
          disabled={page * 25 >= total || busy}
          onClick={() => setPage((p) => p + 1)}
        >
          صفحه بعد
        </button>
      </nav>
    </section>
  );
}
