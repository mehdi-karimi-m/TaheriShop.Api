import { SearchField } from "../components/SearchField";
import { PersianDatePicker } from "../components/PersianDatePicker";
import { startOfPersianDayUtc } from "../persianDate";
import { useEffect, useState, type FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { FileText, Plus, Search, Users, Wallet } from "lucide-react";
import { api, message } from "../api";
import { useSession } from "../session";
import {
  Busy,
  date,
  Field,
  normalizeDigits,
  Notice,
  Password,
  SectionTitle,
} from "../ui";

type Profile = {
  firstName: string;
  lastName: string;
  mobileNumber: string;
  landlineNumber?: string;
  address?: string;
  email?: string;
};
type Customer = {
  id: string;
  userName: string;
  profile: Profile;
  isActive: boolean;
  version: string;
  createdAtUtc: string;
  openingBalanceReason?: string;
  twoFactorEnabled: boolean;
  twoFactorMethod?: string;
};
type CustomerRow = Profile & {
  id: string;
  userName: string;
  isActive: boolean;
  balance: string | null;
  balanceStatus: string | null;
};
type Directory = {
  items: CustomerRow[];
  totalCount: number;
  pageSize: number;
  canViewAccounts: boolean;
};
type Ledger = {
  balance: string;
  openingBalance: string;
  status: string;
  totalCredits: string;
  totalDebits: string;
  totalCount: number;
  pageSize: number;
  entries: {
    id: string;
    documentId?: string;
    recordedAtUtc?: string;
    sequence: string;
    type: string;
    amount: string;
    balanceAfter: string;
    occurredOn: string;
    reversesTransactionId?: string;
    reason?: string;
  }[];
};
const emptyProfile: Profile = {
  firstName: "",
  lastName: "",
  mobileNumber: "",
  landlineNumber: "",
  address: "",
  email: "",
};
const label = (status: string | null) =>
  status === "Debtor" ? "بدهکار" : status === "Creditor" ? "بستانکار" : "تسویه";
// Monetary strings never pass through JavaScript Number, including values above 2^53.
export function rial(value: string) {
  const match = /^(-?)(\d+)(?:\.(\d+))?$/.exec(value);
  if (!match) return "مبلغ نامعتبر";
  const integer = new Intl.NumberFormat("fa-IR").format(BigInt(match[2]));
  const fraction = match[3]
    ? "٫" + match[3].replace(/\d/g, (digit) => "۰۱۲۳۴۵۶۷۸۹"[+digit])
    : "";
  return (match[1] ? "−" : "") + integer + fraction;
}
function access(permissions: string[]) {
  return {
    manage: permissions.includes("customers.manage"),
    view: permissions.includes("customer-accounts.view"),
  };
}
function ProfileFields({
  profile,
  setProfile,
  lockMobile = false,
}: {
  profile: Profile;
  setProfile: (value: Profile) => void;
  lockMobile?: boolean;
}) {
  const field = (name: keyof Profile, title: string, extra = {}) => (
    <Field
      label={title}
      value={profile[name] ?? ""}
      onChange={(event) =>
        setProfile({ ...profile, [name]: event.target.value })
      }
      {...extra}
    />
  );
  return (
    <>
      <div className="form-grid">
        {field("firstName", "نام", { required: true })}
        {field("lastName", "نام خانوادگی", { required: true })}
        {field("mobileNumber", "شماره همراه", {
          required: true,
          type: "tel",
          dir: "ltr",
          readOnly: lockMobile,
        })}
        {field("landlineNumber", "تلفن ثابت", { type: "tel", dir: "ltr" })}
        {field("email", "نشانی ایمیل", { type: "email", dir: "ltr" })}
      </div>
      {lockMobile && (
        <Notice kind="info">
          برای تغییر شماره همراه، ابتدا باید روش دومرحله‌ای پیامکی غیرفعال شود.
        </Notice>
      )}
      <label className="field">
        <span>آدرس</span>
        <textarea
          rows={3}
          value={profile.address ?? ""}
          onChange={(event) =>
            setProfile({ ...profile, address: event.target.value })
          }
        />
      </label>
    </>
  );
}
function payload(profile: Profile) {
  return {
    ...profile,
    mobileNumber: normalizeDigits(profile.mobileNumber),
    email: profile.email?.trim() || null,
    landlineNumber:
      normalizeDigits(profile.landlineNumber ?? "").trim() || null,
    address: profile.address?.trim() || null,
  };
}
function Paging({
  page,
  total,
  setPage,
}: {
  page: number;
  total: number;
  setPage: (value: number) => void;
}) {
  const last = Math.max(1, Math.ceil(total / 50));
  return (
    <nav className="pagination" aria-label="صفحه‌بندی">
      <span>تعداد کل: {total.toLocaleString("fa-IR")}</span>
      <button
        className="secondary"
        disabled={page === 1}
        onClick={() => setPage(page - 1)}
      >
        قبلی
      </button>
      <span>
        صفحه {page.toLocaleString("fa-IR")} از {last.toLocaleString("fa-IR")}
      </span>
      <button
        className="secondary"
        disabled={page >= last}
        onClick={() => setPage(page + 1)}
      >
        بعدی
      </button>
      {last > 2 && (
        <button
          className="text-button"
          disabled={page >= last}
          onClick={() => setPage(last)}
        >
          آخرین صفحه
        </button>
      )}
    </nav>
  );
}
export function Customers() {
  const { user } = useSession();
  const permissions = access(user!.permissions);
  const navigate = useNavigate();
  const [data, setData] = useState<Directory | null>(null);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(true);
  const [page, setPage] = useState(1);
  const [term, setTerm] = useState("");
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("all");
  const [balanceStatus, setBalanceStatus] = useState("all");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    if (!permissions.view && !permissions.manage) return;
    let active = true;
    setLoading(true);
    setError("");
    const query = new URLSearchParams({
      page: String(page),
      search,
      status,
      balanceStatus,
    });
    api
      .get<Directory>(`/customers?${query}`)
      .then((value) => {
        if (active) setData(value);
      })
      .catch((error) => {
        if (active) setError(message(error));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [
    page,
    search,
    status,
    balanceStatus,
    revision,
    permissions.view,
    permissions.manage,
  ]);
  if (!permissions.view && !permissions.manage)
    return <Notice>اجازه مشاهده مشتریان را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title="مشتریان و حساب‌ها"
        description="مشخصات مشتریان، وضعیت حساب و سوابق مالی را یکجا ببینید."
      >
        {user!.roles.includes("SuperAdmin") && (
          <button
            className="primary"
            onClick={() => navigate("/customers/new")}
          >
            <Plus size={18} />
            مشتری جدید
          </button>
        )}
      </SectionTitle>
      <section className="card">
        <form
          className="customer-filters"
          onSubmit={(event) => {
            event.preventDefault();
            setSearch(normalizeDigits(term.trim()));
            setPage(1);
          }}
        >
          <SearchField
            source="customers"
            onChoose={(s) => {
              setTerm(s.label);
              navigate(`/customers/${s.id}`);
            }}
            label="جست‌وجوی مشتری"
            placeholder="نام، نام کاربری، شماره همراه یا کد مشتری"
            value={term}
            onChange={(event) => setTerm(event.target.value)}
          />
          <label className="field">
            <span>وضعیت فعالیت</span>
            <select
              aria-label="وضعیت فعالیت"
              value={status}
              onChange={(event) => {
                setStatus(event.target.value);
                setPage(1);
              }}
            >
              <option value="all">همه مشتریان</option>
              <option value="active">فعال</option>
              <option value="inactive">غیرفعال</option>
            </select>
          </label>
          {permissions.view && (
            <label className="field">
              <span>وضعیت حساب</span>
              <select
                aria-label="وضعیت حساب"
                value={balanceStatus}
                onChange={(event) => {
                  setBalanceStatus(event.target.value);
                  setPage(1);
                }}
              >
                <option value="all">همه حساب‌ها</option>
                <option value="debtor">بدهکار</option>
                <option value="creditor">بستانکار</option>
                <option value="settled">تسویه</option>
              </select>
            </label>
          )}
          <button className="secondary">
            <Search size={17} />
            جست‌وجو
          </button>
        </form>
        {loading ? (
          <Busy />
        ) : error ? (
          <>
            <Notice>{error}</Notice>
            <button
              className="secondary"
              onClick={() => setRevision((value) => value + 1)}
            >
              تلاش دوباره
            </button>
          </>
        ) : (
          data && (
            <>
              <div className="table-scroll">
                <table dir="rtl">
                  <thead>
                    <tr>
                      <th>مشتری</th>
                      <th>شماره همراه</th>
                      <th>فعالیت</th>
                      {data.canViewAccounts && (
                        <>
                          <th>مانده حساب (ریال)</th>
                          <th>وضعیت حساب</th>
                        </>
                      )}
                      <th>جزئیات</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((customer) => (
                      <tr key={customer.id}>
                        <td>
                          <strong>
                            {customer.firstName} {customer.lastName}
                          </strong>
                          <small className="block muted">
                            کد مشتری: {customer.id}
                          </small>
                        </td>
                        <td>
                          <bdi>{customer.mobileNumber}</bdi>
                        </td>
                        <td>
                          <span
                            className={`tag ${customer.isActive ? "green" : ""}`}
                          >
                            {customer.isActive ? "فعال" : "غیرفعال"}
                          </span>
                        </td>
                        {data.canViewAccounts && (
                          <>
                            <td>
                              <bdi>{rial(customer.balance!)}</bdi>
                            </td>
                            <td>
                              <span
                                className={`tag ${customer.balanceStatus === "Debtor" ? "red" : "green"}`}
                              >
                                {label(customer.balanceStatus)}
                              </span>
                            </td>
                          </>
                        )}
                        <td>
                          <Link
                            className="text-button"
                            to={`/customers/${customer.id}`}
                          >
                            مشاهده مشتری
                          </Link>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {data.items.length === 0 && (
                <div className="empty">
                  <Users />
                  <p>مشتری‌ای با این شرایط یافت نشد.</p>
                </div>
              )}
              <Paging page={page} total={data.totalCount} setPage={setPage} />
            </>
          )
        )}
      </section>
    </>
  );
}
export function NewCustomer() {
  const { user } = useSession();
  const navigate = useNavigate();
  const [profile, setProfile] = useState(emptyProfile);
  const [userName, setUserName] = useState("");
  const [password, setPassword] = useState("");
  const [amount, setAmount] = useState("0");
  const [direction, setDirection] = useState("debt");
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  if (!user!.roles.includes("SuperAdmin"))
    return <Notice>ایجاد حساب مشتری فقط برای مدیر کل سایت مجاز است.</Notice>;
  const normalized = normalizeDigits(amount).replace(/[,،٬\s]/g, "");
  const hasOpening = /^\d+$/.test(normalized) && BigInt(normalized) !== 0n;
  async function submit(event: FormEvent) {
    event.preventDefault();
    setError("");
    if (!/^\d{1,20}$/.test(normalized)) {
      setError("مبلغ باید عدد صحیح ریالی و حداکثر بیست رقم باشد.");
      return;
    }
    setBusy(true);
    try {
      const result = await api.send<{ id: string }>("/customers", {
        userName,
        password,
        profile: payload(profile),
        openingBalance:
          (direction === "debt" && hasOpening ? "-" : "") + normalized,
        openingBalanceReason: reason.trim() || null,
      });
      setPassword("");
      navigate(`/customers/${result.id}`, { replace: true });
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <>
      <SectionTitle
        title="مشتری جدید"
        description="حساب ورود و حساب مالی مشتری با هم ایجاد می‌شوند."
      />
      <section className="card form-card">
        {error && <Notice>{error}</Notice>}
        <form onSubmit={submit}>
          <ProfileFields profile={profile} setProfile={setProfile} />
          <div className="form-grid">
            <Field
              label="نام کاربری"
              value={userName}
              onChange={(event) => setUserName(event.target.value)}
              required
              dir="ltr"
              autoComplete="off"
            />
            <Password
              label="رمز عبور اولیه"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              required
              minLength={8}
              autoComplete="new-password"
            />
          </div>
          <p className="muted">
            رمز عبور حداقل هشت کاراکتر و شامل حرف کوچک و بزرگ انگلیسی، عدد و
            نشانه باشد.
          </p>
          <section className="inset-section">
            <h2>مانده اول دوره</h2>
            <p className="muted">
              مقدار پیش‌فرض صفر است. مانده اول دوره پس از ایجاد مشتری قابل
              بازنویسی نیست؛ اصلاح مالی با حفظ سابقه انجام می‌شود.
            </p>
            <div className="form-grid">
              <Field
                money
                label="مبلغ اول دوره (ریال)"
                value={amount}
                onChange={(event) => setAmount(event.target.value)}
                inputMode="numeric"
                dir="ltr"
                required
                maxLength={26}
              />
              <label className="field">
                <span>نوع مانده اول دوره</span>
                <select
                  aria-label="نوع مانده اول دوره"
                  value={direction}
                  onChange={(event) => setDirection(event.target.value)}
                >
                  <option value="debt">
                    بدهکار؛ مشتری به فروشگاه بدهکار است
                  </option>
                  <option value="credit">
                    بستانکار؛ فروشگاه به مشتری بدهکار است
                  </option>
                </select>
              </label>
            </div>
            <Field
              label="دلیل مانده اول دوره"
              value={reason}
              onChange={(event) => setReason(event.target.value)}
              required={hasOpening}
              maxLength={1000}
            />
          </section>
          <div className="form-actions">
            <button className="primary" disabled={busy}>
              {busy ? "در حال ایجاد مشتری…" : "ایجاد مشتری و حساب"}
            </button>
            <Link className="secondary" to="/customers">
              بازگشت به فهرست
            </Link>
          </div>
        </form>
      </section>
    </>
  );
}
export function CustomerDetail() {
  const { customerId } = useParams();
  const { user } = useSession();
  const permissions = access(user!.permissions);
  const [customer, setCustomer] = useState<Customer | null>(null);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  const [loading, setLoading] = useState(true);
  useEffect(() => {
    if (!permissions.view && !permissions.manage) return;
    let active = true;
    setLoading(true);
    setError("");
    api
      .get<Customer>(`/customers/${customerId}`)
      .then((value) => {
        if (active) setCustomer(value);
      })
      .catch((error) => {
        if (active) setError(message(error));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [customerId, revision, permissions.view, permissions.manage]);
  if (!permissions.view && !permissions.manage)
    return <Notice>اجازه مشاهده مشتریان را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title={
          customer
            ? `${customer.profile.firstName} ${customer.profile.lastName}`
            : "پرونده مشتری"
        }
        description="مشخصات، وضعیت فعالیت و گردش حساب مشتری"
      >
        <Link className="secondary" to="/customers">
          فهرست مشتریان
        </Link>
      </SectionTitle>
      {customerId && (
        <nav className="catalog-navigation" aria-label="عملیات مالی مشتری">
          {user!.permissions.includes("invoices.create") && (
            <Link
              className="secondary"
              to={`/finance/invoices/new?customerId=${customerId}`}
            >
              ثبت فاکتور مشتری
            </Link>
          )}
          {user!.permissions.includes("payments.record") && (
            <Link
              className="secondary"
              to={`/finance/payments/new?customerId=${customerId}`}
            >
              ثبت واریزی مشتری
            </Link>
          )}
          {user!.permissions.includes("transactions.correct") && (
            <Link
              className="secondary"
              to={`/finance/adjustments/new?customerId=${customerId}`}
            >
              ثبت اصلاحیه مشتری
            </Link>
          )}
          {user!.permissions.includes("customer-accounts.view") && (
            <Link className="secondary" to={`/finance/customers/${customerId}`}>
              مشاهده اسناد مالی مشتری
            </Link>
          )}
        </nav>
      )}
      {error ? (
        <>
          <Notice>{error}</Notice>
          <button
            className="secondary"
            onClick={() => setRevision((value) => value + 1)}
          >
            دریافت دوباره اطلاعات
          </button>
        </>
      ) : loading ? (
        <Busy />
      ) : (
        customer && (
          <>
            <section className="card customer-profile">
              <div className="card-heading">
                <h2>مشخصات مشتری</h2>
                <span className={`tag ${customer.isActive ? "green" : ""}`}>
                  {customer.isActive ? "فعال" : "غیرفعال؛ ورود بسته است"}
                </span>
              </div>
              <dl className="details-grid">
                <div>
                  <dt>کد مشتری</dt>
                  <dd>{customer.id}</dd>
                </div>
                <div>
                  <dt>نام کاربری</dt>
                  <dd>
                    <bdi>{customer.userName}</bdi>
                  </dd>
                </div>
                <div>
                  <dt>شماره همراه</dt>
                  <dd>
                    <bdi>{customer.profile.mobileNumber}</bdi>
                  </dd>
                </div>
                <div>
                  <dt>تلفن ثابت</dt>
                  <dd>
                    <bdi>{customer.profile.landlineNumber || "ثبت نشده"}</bdi>
                  </dd>
                </div>
                <div>
                  <dt>نشانی ایمیل</dt>
                  <dd>
                    <bdi>{customer.profile.email || "ثبت نشده"}</bdi>
                  </dd>
                </div>
                <div>
                  <dt>زمان ایجاد</dt>
                  <dd>{date(customer.createdAtUtc)}</dd>
                </div>
                <div className="full">
                  <dt>آدرس</dt>
                  <dd>{customer.profile.address || "ثبت نشده"}</dd>
                </div>
              </dl>
              {permissions.manage && (
                <CustomerEdit
                  key={customer.version}
                  customer={customer}
                  changed={() => setRevision((value) => value + 1)}
                />
              )}
            </section>
            {permissions.view && (
              <>
                <Statement endpoint={`/customers/${customer.id}/statement`} />
                {customer.openingBalanceReason && (
                  <section className="card opening-reason">
                    <h2>دلیل ثبت مانده اول دوره</h2>
                    <p>{customer.openingBalanceReason}</p>
                  </section>
                )}
              </>
            )}
          </>
        )
      )}
    </>
  );
}
function CustomerEdit({
  customer,
  changed,
}: {
  customer: Customer;
  changed: () => void;
}) {
  const [profile, setProfile] = useState(customer.profile);
  const [reason, setReason] = useState("");
  const [statusReason, setStatusReason] = useState("");
  const [edit, setEdit] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(event: FormEvent, status = false) {
    event.preventDefault();
    setBusy(true);
    setError("");
    try {
      await api.send(
        `/customers/${customer.id}${status ? "/status" : ""}`,
        status
          ? {
              isActive: !customer.isActive,
              version: customer.version,
              reason: statusReason,
            }
          : { profile: payload(profile), reason, version: customer.version },
        "PUT",
      );
      changed();
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <>
      {error && <Notice>{error}</Notice>}
      <button className="secondary" onClick={() => setEdit(!edit)}>
        {edit ? "بستن ویرایش" : "ویرایش مشخصات"}
      </button>
      {edit && (
        <form
          className="inset-section"
          onSubmit={(event) => void submit(event)}
        >
          <ProfileFields
            profile={profile}
            setProfile={setProfile}
            lockMobile={
              customer.twoFactorEnabled && customer.twoFactorMethod === "Sms"
            }
          />
          <Field
            label="دلیل ویرایش مشخصات"
            value={reason}
            onChange={(event) => setReason(event.target.value)}
            required
            maxLength={1000}
          />
          <button className="primary" disabled={busy}>
            {busy ? "در حال ذخیره…" : "ذخیره مشخصات"}
          </button>
        </form>
      )}
      <details className="inset-section">
        <summary>
          {customer.isActive ? "غیرفعال‌سازی مشتری" : "فعال‌سازی دوباره مشتری"}
        </summary>
        <p>
          سوابق مالی حفظ می‌شوند. غیرفعال‌سازی، ورود مشتری را می‌بندد و نشست‌های
          قبلی او را نامعتبر می‌کند.
        </p>
        <form onSubmit={(event) => void submit(event, true)}>
          <Field
            label="دلیل تغییر وضعیت"
            value={statusReason}
            onChange={(event) => setStatusReason(event.target.value)}
            required
            maxLength={1000}
          />
          <button
            className={customer.isActive ? "danger" : "primary"}
            disabled={busy}
          >
            {customer.isActive ? "غیرفعال کردن مشتری" : "فعال کردن مشتری"}
          </button>
        </form>
      </details>
    </>
  );
}
export function MyStatement() {
  const { user } = useSession();
  if (!user!.roles.includes("Customer"))
    return <Notice>این بخش مخصوص حساب شخصی مشتری است.</Notice>;
  return (
    <>
      <SectionTitle
        title="وضعیت حساب من"
        description="مانده حساب و گردش مالی خود را به ریال ببینید."
      />
      <Statement endpoint="/my/statement" />
    </>
  );
}
export function Statement({ endpoint }: { endpoint: string }) {
  const { user } = useSession();
  const [data, setData] = useState<Ledger | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [page, setPage] = useState(1);
  const [from, setFrom] = useState("");
  const [until, setUntil] = useState("");
  const [filter, setFilter] = useState("");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    api
      .get<Ledger>(`${endpoint}?page=${page}${filter}`)
      .then((value) => {
        if (active) setData(value);
      })
      .catch((error) => {
        if (active) setError(message(error));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [endpoint, page, filter, revision]);
  function apply(event: FormEvent) {
    event.preventDefault();
    const fromUtc = from ? startOfPersianDayUtc(from) : null;
    const untilUtc = until ? startOfPersianDayUtc(until, true) : null;
    if ((from && !fromUtc) || (until && !untilUtc)) {
      setError("تاریخ شمسی معتبر وارد کنید.");
      return;
    }
    if (fromUtc && untilUtc && fromUtc >= untilUtc) {
      setError("تاریخ شروع باید پیش از تاریخ پایان یا برابر آن باشد.");
      return;
    }
    const params = new URLSearchParams();
    if (fromUtc) params.set("fromUtc", fromUtc);
    if (untilUtc) params.set("untilUtc", untilUtc);
    setPage(1);
    setError("");
    setFilter(params.size ? "&" + params : "");
    setRevision((value) => value + 1);
  }
  return (
    <section className="statement-section">
      <header className="statement-heading">
        <h2>
          <FileText size={22} />
          گردش حساب
        </h2>
        <span className="muted">واحد مبالغ: ریال</span>
      </header>
      {data && !loading && !error && (
        <div className="balance-cards">
          <div className="card">
            <span className="muted">مانده فعلی حساب</span>
            <strong
              className={
                data.status === "Debtor" ? "debt-color" : "credit-color"
              }
            >
              {rial(data.balance.replace(/^-/, ""))} <small>ریال</small>
            </strong>
            <span className="tag">{label(data.status)}</span>
          </div>
          <div className="card">
            <span className="muted">مانده اول دوره</span>
            <strong>
              {rial(data.openingBalance.replace(/^-/, ""))} <small>ریال</small>
            </strong>
            <span className="tag">
              {label(
                data.openingBalance.startsWith("-")
                  ? "Debtor"
                  : data.openingBalance === "0"
                    ? "Settled"
                    : "Creditor",
              )}
            </span>
          </div>
          <div className="card">
            <span className="muted">جمع افزایش اعتبار در فیلتر فعلی</span>
            <strong>
              {rial(data.totalCredits)} <small>ریال</small>
            </strong>
            <small className="muted">شامل همه صفحه‌های نتیجه</small>
          </div>
          <div className="card">
            <span className="muted">جمع افزایش بدهی در فیلتر فعلی</span>
            <strong>
              {rial(data.totalDebits)} <small>ریال</small>
            </strong>
            <small className="muted">شامل همه صفحه‌های نتیجه</small>
          </div>
        </div>
      )}
      <div className="card">
        <form className="statement-filters" onSubmit={apply}>
          <PersianDatePicker
            label="از تاریخ (شمسی)"
            value={from}
            onChange={setFrom}
          />
          <PersianDatePicker
            label="تا تاریخ (شمسی، شامل این روز)"
            value={until}
            onChange={setUntil}
          />
          <button className="secondary">اعمال بازه</button>
          <button
            type="button"
            className="text-button"
            onClick={() => {
              setFrom("");
              setUntil("");
              setPage(1);
              setFilter("");
              setRevision((value) => value + 1);
            }}
          >
            نمایش همه
          </button>
        </form>
        <p className="ledger-note">
          ترتیب سطرها بر اساس ثبت تراکنش است. مانده هر سطر، مانده پس از همان ثبت
          است؛ فیلتر تاریخ، مانده فعلی حساب یا مانده‌های ثبت‌شده را تغییر
          نمی‌دهد.
        </p>
        {loading ? (
          <Busy />
        ) : error ? (
          <>
            <Notice>{error}</Notice>
            <button
              className="secondary"
              onClick={() => setRevision((value) => value + 1)}
            >
              تلاش دوباره
            </button>
          </>
        ) : (
          data && (
            <>
              <div className="table-scroll">
                <table dir="rtl">
                  <thead>
                    <tr>
                      <th>ردیف ثبت</th>
                      <th>زمان تراکنش</th>
                      <th>نوع و شرح</th>
                      <th>افزایش بدهی (ریال)</th>
                      <th>افزایش اعتبار (ریال)</th>
                      <th>مانده پس از ثبت (ریال)</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.entries.map((entry) => (
                      <tr key={entry.id}>
                        <td>{entry.sequence}</td>
                        <td>{date(entry.occurredOn)}</td>
                        <td>
                          <strong>
                            {entry.type === "Deposit" ||
                            entry.type === "Payment"
                              ? "واریزی"
                              : entry.type === "Withdrawal"
                                ? "افزایش بدهی"
                                : entry.type === "Invoice"
                                  ? "ثبت فاکتور"
                                  : entry.type === "Return"
                                    ? "مرجوعی"
                                    : entry.type === "Adjustment"
                                      ? "اصلاحیه حساب"
                                      : "اصلاحیه برگشت تراکنش"}
                          </strong>
                          {entry.documentId && (
                            <small className="block">
                              <Link
                                to={`${user!.roles.includes("Customer") ? "/my/documents" : "/finance/documents"}/${entry.documentId}`}
                              >
                                مشاهده سند شماره {entry.documentId}
                              </Link>
                            </small>
                          )}
                          {entry.recordedAtUtc && (
                            <small className="block muted">
                              زمان ثبت: {date(entry.recordedAtUtc)}
                            </small>
                          )}
                          {entry.reason && (
                            <small className="block">شرح: {entry.reason}</small>
                          )}
                          <small className="block muted">
                            شناسه: <bdi>{entry.id}</bdi>
                          </small>
                          {entry.reversesTransactionId && (
                            <small className="block muted">
                              برگشت شناسه:{" "}
                              <bdi>{entry.reversesTransactionId}</bdi>
                            </small>
                          )}
                        </td>
                        <td>
                          {entry.amount.startsWith("-")
                            ? rial(entry.amount.slice(1))
                            : "—"}
                        </td>
                        <td>
                          {!entry.amount.startsWith("-")
                            ? rial(entry.amount)
                            : "—"}
                        </td>
                        <td>
                          <strong>
                            {rial(entry.balanceAfter.replace(/^-/, ""))}
                          </strong>
                          <small className="block">
                            وضعیت:{" "}
                            {label(
                              entry.balanceAfter.startsWith("-")
                                ? "Debtor"
                                : entry.balanceAfter === "0"
                                  ? "Settled"
                                  : "Creditor",
                            )}
                          </small>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {data.entries.length === 0 && (
                <div className="empty">
                  <Wallet />
                  <p>تراکنشی در این بازه ثبت نشده است.</p>
                  <p className="muted">
                    مانده اول دوره در کارت بالای صفحه نمایش داده می‌شود.
                  </p>
                </div>
              )}
              <Paging page={page} total={data.totalCount} setPage={setPage} />
            </>
          )
        )}
      </div>
    </section>
  );
}
