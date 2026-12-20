import { SearchField } from "../components/SearchField";
import { PersianDatePicker } from "../components/PersianDatePicker";
import { formatAuditDetails, persianDateTimeUtc } from "../persianDate";
import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { ChevronLeft, ChevronRight, Plus, Settings2, X } from "lucide-react";
import { api, message } from "../api";
import {
  Busy,
  date,
  Field,
  normalizeDigits,
  Notice,
  Password,
  permissionLabels,
  roleLabel,
  SectionTitle,
  suspensionLabel,
} from "../ui";
import type { Audit, PermissionSettings, Settings, User } from "../types";
function AdminProof({
  password,
  reason,
  setPassword,
  setReason,
}: {
  password: string;
  reason: string;
  setPassword: (value: string) => void;
  setReason: (value: string) => void;
}) {
  return (
    <>
      <Field
        label="دلیل تغییر"
        value={reason}
        onChange={(event) => setReason(event.target.value)}
        required
        maxLength={1000}
      />
      <Password
        label="رمز عبور خودتان برای تأیید"
        value={password}
        onChange={(event) => setPassword(event.target.value)}
        required
        autoComplete="current-password"
      />
    </>
  );
}
function Suspend({
  title,
  until,
  indefinitely,
  save,
}: {
  title: string;
  until: string | null;
  indefinitely: boolean;
  save: (body: object) => Promise<void>;
}) {
  const [mode, setMode] = useState("timed");
  const [end, setEnd] = useState("");
  const [password, setPassword] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(event: FormEvent) {
    event.preventDefault();
    setError("");
    setSuccess("");
    const converted = persianDateTimeUtc(end);
    const parsed = converted ? new Date(converted) : null;
    if (
      mode === "timed" &&
      (!parsed || !Number.isFinite(parsed.getTime()) || parsed <= new Date())
    ) {
      setError("زمان پایان باید در آینده باشد.");
      return;
    }
    setBusy(true);
    try {
      await save({
        password,
        reason,
        untilUtc: mode === "timed" ? parsed!.toISOString() : null,
        indefinitely: mode === "manual",
      });
      setPassword("");
      setReason("");
      setSuccess("تنظیمات اجرای دومرحله‌ای ذخیره شد.");
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <section className="inset-section">
      <h3>{title}</h3>
      <p className="muted">
        وضعیت فعلی: {suspensionLabel(until, indefinitely)}
      </p>
      <p>
        تعلیق، الزام کد دوم را کنار می‌گذارد و تنظیمات کاربر را حفظ می‌کند. این
        تغییر برای هر دو روش پیامکی و اپلیکیشن اعمال می‌شود.
      </p>
      {error && <Notice>{error}</Notice>}
      {success && <Notice kind="success">{success}</Notice>}
      <form onSubmit={submit}>
        <label className="field">
          <span>نوع تغییر</span>
          <select
            aria-label="نوع تغییر"
            value={mode}
            onChange={(event) => setMode(event.target.value)}
          >
            <option value="timed">تعلیق تا زمان مشخص</option>
            <option value="manual">تعلیق تا فعال‌سازی دستی</option>
            <option value="resume">فعال‌سازی دوباره الزام کد دوم</option>
          </select>
        </label>
        {mode === "timed" && (
          <PersianDatePicker
            withTime
            label="زمان پایان (شمسی، به وقت تهران)"
            value={end}
            onChange={setEnd}
            required
          />
        )}
        <AdminProof {...{ password, reason, setPassword, setReason }} />
        <button
          className={mode === "resume" ? "primary" : "danger"}
          disabled={busy}
        >
          {busy
            ? "در حال ذخیره…"
            : mode === "resume"
              ? "فعال‌سازی دوباره"
              : "ثبت تعلیق"}
        </button>
      </form>
    </section>
  );
}
function Paged({
  page,
  length,
  setPage,
}: {
  page: number;
  length: number;
  setPage: (page: number) => void;
}) {
  return (
    <nav className="pagination" aria-label="صفحه‌بندی">
      <button
        className="secondary"
        disabled={page === 1}
        onClick={() => setPage(page - 1)}
      >
        <ChevronRight size={17} />
        قبلی
      </button>
      <span>صفحه {page.toLocaleString("fa-IR")}</span>
      <button
        className="secondary"
        disabled={length < 50}
        onClick={() => setPage(page + 1)}
      >
        بعدی
        <ChevronLeft size={17} />
      </button>
    </nav>
  );
}
export function Users() {
  const [users, setUsers] = useState<User[]>([]);
  const [page, setPage] = useState(1);
  const [query, setQuery] = useState("");
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [create, setCreate] = useState(false);
  const [selected, setSelected] = useState<User | null>(null);
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    api
      .get<User[]>(
        `/admin/users?page=${page}&search=${encodeURIComponent(query)}`,
      )
      .then((data) => {
        if (active) setUsers(data);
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
  }, [page, revision, query]);
  const visible = users.filter((user) =>
    `${user.firstName} ${user.lastName} ${user.userName} ${user.mobileNumber}`.includes(
      normalizeDigits(query),
    ),
  );
  return (
    <>
      <SectionTitle
        title="مدیریت کاربران"
        description="حساب مشتریان و همکاران را بسازید و دسترسی‌هایشان را مدیریت کنید."
      >
        <button
          className="primary"
          onClick={() => {
            setCreate(true);
            setSelected(null);
          }}
        >
          <Plus size={19} />
          کاربر جدید
        </button>
      </SectionTitle>
      {create ? (
        <CreateUser
          close={() => setCreate(false)}
          done={() => {
            setCreate(false);
            setRevision((value) => value + 1);
          }}
        />
      ) : selected ? (
        <UserSettings
          user={selected}
          close={() => {
            setSelected(null);
            setRevision((value) => value + 1);
          }}
        />
      ) : (
        <section className="card">
          <div className="list-toolbar">
            <h2>فهرست کاربران</h2>
            <SearchField
              label="جست‌وجوی کاربران"
              source="users"
              value={query}
              placeholder="جستجوی نام یا نام کاربری…"
              onChange={(event) => setQuery(event.target.value)}
              onChoose={(s) => {
                setQuery(s.detail ?? s.label);
                setPage(1);
              }}
            />
          </div>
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
            <>
              <div className="table-scroll">
                <table dir="rtl">
                  <thead>
                    <tr>
                      <th>نام و نام خانوادگی</th>
                      <th>نام کاربری</th>
                      <th>شماره همراه</th>
                      <th>ورود دومرحله‌ای</th>
                      <th>مدیریت</th>
                    </tr>
                  </thead>
                  <tbody>
                    {visible.map((user) => (
                      <tr key={user.id}>
                        <td>
                          <div className="person">
                            <span className="avatar">
                              {user.firstName.slice(0, 1)}
                            </span>
                            <strong>
                              {user.firstName} {user.lastName}
                            </strong>
                          </div>
                        </td>
                        <td>
                          <bdi>{user.userName}</bdi>
                        </td>
                        <td>
                          <bdi>{user.mobileNumber}</bdi>
                        </td>
                        <td>
                          <span
                            className={`tag ${user.twoFactorEnabled ? "green" : ""}`}
                          >
                            {user.twoFactorEnabled
                              ? user.twoFactorMethod === "Sms"
                                ? "فعال با پیامک"
                                : "فعال با اپلیکیشن"
                              : "غیرفعال"}
                          </span>
                        </td>
                        <td>
                          <button
                            className="text-button"
                            aria-label={`تنظیمات ${user.firstName} ${user.lastName}`}
                            onClick={() => setSelected(user)}
                          >
                            <Settings2 size={17} />
                            تنظیمات
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {visible.length === 0 && (
                <p className="empty">کاربری در این صفحه یافت نشد.</p>
              )}
              <Paged page={page} length={users.length} setPage={setPage} />
            </>
          )}
        </section>
      )}
    </>
  );
}
function DetailHeader({ title, close }: { title: string; close: () => void }) {
  return (
    <div className="card-heading">
      <h2>{title}</h2>
      <button className="secondary" onClick={close}>
        <X size={17} />
        بستن
      </button>
    </div>
  );
}
function CreateUser({ close, done }: { close: () => void; done: () => void }) {
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = new FormData(form);
    const value = (key: string) => String(data.get(key) ?? "").trim();
    setError("");
    setBusy(true);
    try {
      await api.send("/admin/users", {
        userName: value("userName"),
        password: String(data.get("password")),
        role: value("role"),
        profile: {
          firstName: value("firstName"),
          lastName: value("lastName"),
          mobileNumber: normalizeDigits(value("mobileNumber")),
          landlineNumber: normalizeDigits(value("landlineNumber")) || null,
          address: value("address") || null,
          email: value("email") || null,
        },
      });
      form.reset();
      done();
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <section className="card form-card">
      <DetailHeader title="ایجاد حساب کاربری" close={close} />
      <p className="muted">
        نام، نام خانوادگی و شماره همراه الزامی‌اند. هر شماره همراه فقط برای یک
        حساب قابل ثبت است.
      </p>
      {error && <Notice>{error}</Notice>}
      <form onSubmit={submit}>
        <div className="form-grid">
          <Field
            name="firstName"
            label="نام"
            required
            autoComplete="given-name"
          />
          <Field
            name="lastName"
            label="نام خانوادگی"
            required
            autoComplete="family-name"
          />
          <Field
            name="mobileNumber"
            label="شماره همراه"
            type="tel"
            dir="ltr"
            required
            autoComplete="tel"
          />
          <Field name="landlineNumber" label="تلفن ثابت" type="tel" dir="ltr" />
          <Field
            name="email"
            label="نشانی ایمیل"
            type="email"
            dir="ltr"
            autoComplete="email"
          />
          <Field
            name="userName"
            label="نام کاربری"
            dir="ltr"
            autoComplete="off"
            required
            maxLength={256}
          />
          <Password
            name="password"
            label="رمز عبور اولیه"
            required
            minLength={8}
            autoComplete="new-password"
          />
          <label className="field">
            <span>نقش کاربر</span>
            <select aria-label="نقش کاربر" name="role" defaultValue="Customer">
              <option value="Customer">مشتری</option>
              <option value="Operator">اپراتور</option>
              <option value="SuperAdmin">مدیر کل</option>
            </select>
          </label>
        </div>
        <label className="field">
          <span>آدرس</span>
          <textarea name="address" rows={3} autoComplete="street-address" />
        </label>
        <p className="muted">
          رمز عبور باید حداقل هشت کاراکتر و شامل حرف کوچک و بزرگ انگلیسی، عدد و
          نشانه باشد. ورود دومرحله‌ای در شروع غیرفعال است.
        </p>
        <button className="primary" disabled={busy}>
          {busy ? "در حال ایجاد حساب…" : "ایجاد حساب"}
        </button>
      </form>
    </section>
  );
}
function UserSettings({
  user: initial,
  close,
}: {
  user: User;
  close: () => void;
}) {
  const [user, setUser] = useState(initial);
  const [settings, setSettings] = useState<PermissionSettings | null>(null);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    let active = true;
    api
      .get<PermissionSettings>(`/admin/users/${user.id}/permissions`)
      .then((data) => {
        if (active) {
          setSettings(data);
          setError("");
        }
      })
      .catch((error) => {
        if (active) setError(message(error));
      });
    return () => {
      active = false;
    };
  }, [user.id, revision]);
  return (
    <section className="card form-card">
      <DetailHeader
        title={`تنظیمات ${user.firstName} ${user.lastName}`}
        close={close}
      />
      <dl className="details-grid">
        <div>
          <dt>نام کاربری</dt>
          <dd>
            <bdi>{user.userName}</bdi>
          </dd>
        </div>
        <div>
          <dt>شماره همراه</dt>
          <dd>
            <bdi>{user.mobileNumber}</bdi>
          </dd>
        </div>
        <div>
          <dt>نقش</dt>
          <dd>
            {settings?.roles.map(roleLabel).join("، ") ?? "در حال دریافت…"}
          </dd>
        </div>
        <div>
          <dt>تلفن ثابت</dt>
          <dd>
            <bdi>{user.landlineNumber || "ثبت نشده"}</bdi>
          </dd>
        </div>
        <div>
          <dt>نشانی ایمیل</dt>
          <dd>
            <bdi>{user.email || "ثبت نشده"}</bdi>
          </dd>
        </div>
        <div>
          <dt>آدرس</dt>
          <dd>{user.address || "ثبت نشده"}</dd>
        </div>
      </dl>
      {error ? (
        <>
          <Notice>{error}</Notice>
          <button
            className="secondary"
            onClick={() => setRevision((value) => value + 1)}
          >
            دریافت دوباره دسترسی‌ها
          </button>
        </>
      ) : !settings ? (
        <Busy />
      ) : settings.roles.includes("Operator") ? (
        <Permissions key={user.id} userId={user.id} settings={settings} />
      ) : (
        <Notice kind="info">
          تنظیم اختصاصی دسترسی‌ها برای اپراتور قابل انجام است. مدیر کل به همه
          بخش‌ها دسترسی دارد.
        </Notice>
      )}
      <Suspend
        title="اجرای ورود دومرحله‌ای این کاربر"
        until={user.twoFactorSuspendedUntilUtc}
        indefinitely={user.twoFactorSuspendedIndefinitely}
        save={async (body) => {
          await api.send(
            `/admin/users/${user.id}/two-factor-suspension`,
            body,
            "PUT",
          );
          const state = body as {
            untilUtc: string | null;
            indefinitely: boolean;
          };
          setUser({
            ...user,
            twoFactorSuspendedUntilUtc: state.untilUtc,
            twoFactorSuspendedIndefinitely: state.indefinitely,
          });
        }}
      />
    </section>
  );
}
function Permissions({
  userId,
  settings,
}: {
  userId: string;
  settings: PermissionSettings;
}) {
  const [overrides, setOverrides] = useState(settings.overrides);
  const [password, setPassword] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError("");
    setSuccess("");
    try {
      await api.send(
        `/admin/users/${userId}/permissions`,
        { password, reason, overrides },
        "PUT",
      );
      setPassword("");
      setReason("");
      setSuccess("دسترسی‌های اپراتور ذخیره شد.");
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <section className="inset-section">
      <h3>دسترسی‌های اپراتور</h3>
      <p className="muted">
        برای هر بخش، دسترسی پیش‌فرض نقش را نگه دارید یا آن را تغییر دهید.
      </p>
      {error && <Notice>{error}</Notice>}
      {success && <Notice kind="success">{success}</Notice>}
      <form onSubmit={submit}>
        <div className="permission-list">
          {settings.catalog.map((permission) => (
            <label key={permission}>
              <span>{permissionLabels[permission] ?? "دسترسی دیگر"}</span>
              <select
                aria-label={permissionLabels[permission] ?? permission}
                value={
                  permission in overrides
                    ? String(overrides[permission])
                    : "default"
                }
                onChange={(event) =>
                  setOverrides((previous) => {
                    const next = { ...previous };
                    if (event.target.value === "default")
                      delete next[permission];
                    else next[permission] = event.target.value === "true";
                    return next;
                  })
                }
              >
                <option value="default">
                  پیش‌فرض (
                  {settings.operatorDefaults.includes(permission)
                    ? "مجاز"
                    : "غیرمجاز"}
                  )
                </option>
                <option value="true">مجاز</option>
                <option value="false">غیرمجاز</option>
              </select>
            </label>
          ))}
        </div>
        <AdminProof {...{ password, reason, setPassword, setReason }} />
        <button className="primary" disabled={busy}>
          {busy ? "در حال ذخیره…" : "ذخیره دسترسی‌ها"}
        </button>
      </form>
    </section>
  );
}
export function SecurityAdmin() {
  const [settings, setSettings] = useState<Settings | null>(null);
  const [revision, setRevision] = useState(0);
  const [error, setError] = useState("");
  const [provider, setProvider] = useState("");
  const [password, setPassword] = useState("");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [success, setSuccess] = useState("");
  useEffect(() => {
    let active = true;
    api
      .get<Settings>("/admin/security")
      .then((data) => {
        if (active) {
          setSettings(data);
          setProvider(data.captchaProvider ?? "");
          setError("");
        }
      })
      .catch((error) => {
        if (active) setError(message(error));
      });
    return () => {
      active = false;
    };
  }, [revision]);
  async function saveCaptcha(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError("");
    setSuccess("");
    try {
      await api.send(
        "/admin/security/captcha",
        { password, reason, provider },
        "PUT",
      );
      setPassword("");
      setReason("");
      setSettings((settings) => ({ ...settings!, captchaProvider: provider }));
      setSuccess("روش بررسی امنیت ورود تغییر کرد.");
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <>
      <SectionTitle
        title="تنظیمات امنیتی سایت"
        description="بررسی امنیت ورود و اجرای دومرحله‌ای را در شرایط لازم مدیریت کنید."
      />
      {error && <Notice>{error}</Notice>}
      {!settings ? (
        error ? (
          <button
            className="secondary"
            onClick={() => setRevision((value) => value + 1)}
          >
            تلاش دوباره
          </button>
        ) : (
          <Busy />
        )
      ) : (
        <div className="admin-security-grid">
          <section className="card">
            <h2>بررسی امنیت ورود</h2>
            <p className="muted">
              انتخاب فعلی:{" "}
              {settings.captchaProvider === "InternalImage"
                ? "تصویر امنیتی داخلی"
                : settings.captchaProvider === "GoogleRecaptcha"
                  ? "سرویس Google reCAPTCHA"
                  : "پیش‌فرض تنظیمات سرور"}
            </p>
            <p>
              در صورت اختلال سرویس Google، تصویر امنیتی داخلی را فعال کنید.
              تغییر روش برای ورودهای بعدی اعمال می‌شود.
            </p>
            {success && <Notice kind="success">{success}</Notice>}
            <form onSubmit={saveCaptcha}>
              <label className="field">
                <span>روش بررسی امنیت</span>
                <select
                  aria-label="روش بررسی امنیت"
                  value={provider}
                  onChange={(event) => setProvider(event.target.value)}
                  required
                >
                  <option value="" disabled>
                    انتخاب روش
                  </option>
                  <option value="GoogleRecaptcha">
                    سرویس Google reCAPTCHA v3
                  </option>
                  <option value="InternalImage">تصویر امنیتی داخلی</option>
                </select>
              </label>
              <AdminProof {...{ password, reason, setPassword, setReason }} />
              <button className="primary" disabled={busy}>
                {busy ? "در حال ذخیره…" : "ذخیره روش بررسی"}
              </button>
            </form>
          </section>
          <section className="card">
            <Notice kind="info">
              تغییر این بخش روی ورود همه کاربران، شامل مدیران و مشتریان اثر
              دارد. برای تعلیق یک نفر، از تنظیمات همان کاربر استفاده کنید.
            </Notice>
            <Suspend
              title="اجرای ورود دومرحله‌ای همه کاربران"
              until={settings.twoFactorSuspendedUntilUtc}
              indefinitely={settings.twoFactorSuspendedIndefinitely}
              save={async (body) => {
                await api.send(
                  "/admin/security/two-factor-suspension",
                  body,
                  "PUT",
                );
                const state = body as {
                  untilUtc: string | null;
                  indefinitely: boolean;
                };
                setSettings({
                  ...settings,
                  twoFactorSuspendedUntilUtc: state.untilUtc,
                  twoFactorSuspendedIndefinitely: state.indefinitely,
                });
              }}
            />
          </section>
        </div>
      )}
    </>
  );
}
const auditLabels: Record<string, string> = {
  FinancialInvoicePosted: "ثبت فاکتور",
  FinancialPaymentPosted: "ثبت واریزی",
  FinancialAdjustmentPosted: "ثبت اصلاحیه حساب",
  FinancialReturnPosted: "ثبت مرجوعی",
  InstallmentPlanCreated: "تنظیم برنامه اقساط",
  InstallmentPlanCancelled: "توقف برنامه اقساط",
  FinancialReversalPosted: "برگشت سند مالی",
  ProductCreated: "تعریف محصول",
  ProductUpdated: "ویرایش محصول",
  CategorySaved: "ثبت دسته‌بندی",
  CatalogPricingSaved: "تنظیم عمومی قیمت اقساط",
  CustomerPricingSaved: "تنظیم درصد اختصاصی مشتری",
  CustomerCreated: "ایجاد مشتری و حساب مالی",
  CustomerProfileChanged: "ویرایش مشخصات مشتری",
  CustomerStatusChanged: "تغییر وضعیت فعالیت مشتری",
  CaptchaProviderChanged: "تغییر روش بررسی امنیت",
  GlobalTwoFactorSuspensionChanged: "تغییر اجرای دومرحله‌ای عمومی",
  TwoFactorSuspensionChanged: "تغییر اجرای دومرحله‌ای کاربر",
  UserCreated: "ایجاد کاربر",
  PermissionsChanged: "تغییر دسترسی‌ها",
  TwoFactorEnabled: "فعال‌سازی دومرحله‌ای",
  TwoFactorDisabled: "غیرفعال‌سازی دومرحله‌ای",
};
export function SecurityAudit() {
  const [records, setRecords] = useState<Audit[]>([]);
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    let active = true;
    setLoading(true);
    setError("");
    api
      .get<Audit[]>(`/admin/security/audit?page=${page}`)
      .then((data) => {
        if (active) setRecords(data);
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
  }, [page, revision]);
  return (
    <>
      <SectionTitle
        title="سوابق تغییرات امنیتی"
        description="تغییرات دسترسی و تنظیمات ورود با حفظ شناسه عامل و زمان ثبت نمایش داده می‌شوند."
      />
      <section className="card">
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
          <>
            <div className="table-scroll">
              <table dir="rtl">
                <thead>
                  <tr>
                    <th>رویداد</th>
                    <th>زمان</th>
                    <th>عامل و جزئیات</th>
                  </tr>
                </thead>
                <tbody>
                  {records.map((record) => (
                    <tr key={record.id}>
                      <td>{auditLabels[record.action] ?? "رویداد امنیتی"}</td>
                      <td>{date(record.createdAtUtc)}</td>
                      <td>
                        <details>
                          <summary>مشاهده جزئیات</summary>
                          <p>
                            شناسه عامل: <bdi>{record.actorId}</bdi>
                          </p>
                          {record.targetUserId && (
                            <p>
                              شناسه کاربر: <bdi>{record.targetUserId}</bdi>
                            </p>
                          )}
                          <AuditDetails details={record.details} />
                        </details>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {records.length === 0 && (
              <p className="empty">رویدادی ثبت نشده است.</p>
            )}
            <Paged page={page} length={records.length} setPage={setPage} />
          </>
        )}
      </section>
    </>
  );
}
function AuditDetails({ details }: { details: string }) {
  let reason: ReactNode;
  try {
    const data = JSON.parse(details);
    reason = data.Reason ?? data.reason;
  } catch {
    /* Older events store a role or method string. */
  }
  return (
    <>
      {reason && <p>دلیل: {reason}</p>}
      <details>
        <summary>مشاهده داده ثبت‌شده</summary>
        <pre dir="ltr">{formatAuditDetails(details)}</pre>
      </details>
    </>
  );
}
