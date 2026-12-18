import { useState, type FormEvent } from "react";
import { QRCodeSVG } from "qrcode.react";
import {
  Check,
  Download,
  KeyRound,
  MessageSquare,
  ShieldCheck,
  Smartphone,
} from "lucide-react";
import { api, message } from "../api";
import { useSession } from "../session";
import {
  Busy,
  Field,
  normalizeDigits,
  Notice,
  Password,
  SectionTitle,
  suspensionLabel,
} from "../ui";
import type { Challenge } from "../types";
export function Security() {
  const { user, refresh } = useSession();
  const [method, setMethod] = useState<"Authenticator" | "Sms">(
    "Authenticator",
  );
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [setup, setSetup] = useState<{
    sharedKey: string;
    authenticatorUri: string;
  } | null>(null);
  const [challenge, setChallenge] = useState<Challenge | null>(null);
  const [recovery, setRecovery] = useState(false);
  const [codes, setCodes] = useState<string[]>([]);
  const [saved, setSaved] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const enabled = user!.twoFactorEnabled;
  const sms = enabled ? user!.twoFactorMethod === "Sms" : method === "Sms";
  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    setSuccess("");
    try {
      await action();
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  async function begin(event: FormEvent) {
    event.preventDefault();
    await run(async () => {
      if (sms) {
        setChallenge(
          await api.send<Challenge>("/security/two-factor/sms/send", {
            password,
            purpose: enabled ? "DisableTwoFactor" : "EnableSms",
          }),
        );
        setSuccess("کد تأیید ارسال شد.");
      } else {
        setSetup(
          await api.send("/security/two-factor/authenticator/setup", {
            password,
          }),
        );
        await refresh();
      }
    });
  }
  async function finish(event: FormEvent) {
    event.preventDefault();
    await run(async () => {
      const normalizedCode = normalizeDigits(code).trim();
      const path = enabled
        ? "disable"
        : sms
          ? "sms/enable"
          : "authenticator/enable";
      const result = await api.send<{ recoveryCodes?: string[] }>(
        `/security/two-factor/${path}`,
        {
          password,
          code: normalizedCode,
          challengeId: challenge?.challengeId,
          useRecoveryCode: recovery,
        },
      );
      setCodes(result.recoveryCodes ?? []);
      setSaved(false);
      setPassword("");
      setCode("");
      setSetup(null);
      setChallenge(null);
      setSuccess(
        enabled
          ? "ورود دومرحله‌ای غیرفعال شد."
          : "ورود دومرحله‌ای با موفقیت فعال شد. کدهای بازیابی را نگه دارید.",
      );
      await refresh();
    });
  }
  function download() {
    const blob = new Blob(
      [
        "TaheriShop recovery codes\nStore privately. Each code works once.\n\n" +
          codes.join("\n"),
      ],
      { type: "text/plain;charset=utf-8" },
    );
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = "taherishop-recovery-codes.txt";
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
  return (
    <>
      <SectionTitle
        title="امنیت حساب"
        description="روش ورود خود را مدیریت کنید و یک قدم بیشتر از حساب‌تان محافظت کنید."
      />
      <div className="security-layout">
        <section className="card security-main">
          <div className="card-heading">
            <span className="feature-icon">
              <ShieldCheck />
            </span>
            <div>
              <h2>ورود دومرحله‌ای</h2>
              <p className="muted">
                وضعیت فعلی:{" "}
                {enabled
                  ? sms
                    ? "فعال با پیامک"
                    : "فعال با برنامه احراز هویت"
                  : "غیرفعال"}
              </p>
            </div>
            <span className={`tag ${enabled ? "green" : ""}`}>
              {enabled ? "فعال" : "اختیاری"}
            </span>
          </div>
          {error && <Notice>{error}</Notice>}
          {success && <Notice kind="success">{success}</Notice>}
          {(user!.twoFactorSuspendedIndefinitely ||
            (user!.twoFactorSuspendedUntilUtc &&
              new Date(user!.twoFactorSuspendedUntilUtc) > new Date())) && (
            <Notice kind="info">
              اجرای ورود دومرحله‌ای توسط مدیر تعلیق شده است؛{" "}
              {suspensionLabel(
                user!.twoFactorSuspendedUntilUtc,
                user!.twoFactorSuspendedIndefinitely,
              )}
              .
            </Notice>
          )}
          {codes.length > 0 ? (
            <div className="recovery-box">
              <h3>کدهای بازیابی شما</h3>
              <p>
                این کدها فقط اکنون نمایش داده می‌شوند. هر کد یک‌بار قابل استفاده
                است؛ آن‌ها را در جای امن و دور از دسترس دیگران نگه دارید.
              </p>
              <div className="recovery-codes" dir="ltr">
                {codes.map((item) => (
                  <code key={item}>{item}</code>
                ))}
              </div>
              <button className="secondary" onClick={download}>
                <Download size={17} />
                دانلود کدها
              </button>
              <label className="check">
                <input
                  type="checkbox"
                  checked={saved}
                  onChange={(event) => setSaved(event.target.checked)}
                />
                کدها را در جای امن ذخیره کردم.
              </label>
              <button
                className="primary"
                disabled={!saved}
                onClick={() => setCodes([])}
              >
                <Check size={17} />
                پایان تنظیمات
              </button>
            </div>
          ) : (
            <>
              {!enabled && !setup && !challenge && (
                <div className="method-options">
                  <button
                    className={
                      method === "Authenticator" ? "method selected" : "method"
                    }
                    onClick={() => {
                      setMethod("Authenticator");
                      setError("");
                    }}
                  >
                    <Smartphone />
                    <strong>برنامه احراز هویت</strong>
                    <span>مانند Google Authenticator</span>
                  </button>
                  <button
                    className={method === "Sms" ? "method selected" : "method"}
                    onClick={() => {
                      setMethod("Sms");
                      setError("");
                    }}
                  >
                    <MessageSquare />
                    <strong>پیامک</strong>
                    <span>ارسال کد به شماره همراه شما</span>
                  </button>
                </div>
              )}
              {setup && (
                <div className="setup-qr">
                  <h3>اتصال برنامه احراز هویت</h3>
                  <p>
                    این تصویر را با برنامه اسکن کنید یا کلید زیر را دستی وارد
                    کنید.
                  </p>
                  <div className="qr-image">
                    <QRCodeSVG
                      value={setup.authenticatorUri}
                      size={180}
                      title="کد اتصال برنامه احراز هویت"
                    />
                  </div>
                  <code className="setup-key" dir="ltr">
                    {setup.sharedKey}
                  </code>
                </div>
              )}
              {enabled && (
                <p>
                  برای غیرفعال کردن، رمز عبور و کد تأیید فعلی یا یکی از کدهای
                  بازیابی را وارد کنید. برای تغییر روش، ابتدا روش فعلی را
                  غیرفعال کنید.
                </p>
              )}
              {enabled && (
                <label className="check">
                  <input
                    type="checkbox"
                    checked={recovery}
                    onChange={(event) => {
                      setRecovery(event.target.checked);
                      setCode("");
                    }}
                  />
                  استفاده از کد بازیابی برای غیرفعال کردن
                </label>
              )}
              <form
                onSubmit={
                  setup || challenge || (enabled && (!sms || recovery))
                    ? finish
                    : begin
                }
              >
                {(!challenge || enabled) && (
                  <Password
                    label="رمز عبور فعلی"
                    value={password}
                    onChange={(event) => setPassword(event.target.value)}
                    required
                    autoComplete="current-password"
                  />
                )}
                {(setup || challenge || (enabled && (!sms || recovery))) && (
                  <Field
                    label={recovery ? "کد بازیابی" : "کد تأیید"}
                    value={code}
                    onChange={(event) => setCode(event.target.value)}
                    autoComplete="one-time-code"
                    inputMode={recovery ? "text" : "numeric"}
                    dir="ltr"
                    required
                  />
                )}
                <div className="form-actions">
                  <button
                    className={enabled ? "danger" : "primary"}
                    disabled={busy}
                  >
                    {busy ? (
                      <Busy label="در حال بررسی…" />
                    ) : enabled ? (
                      sms && !challenge && !recovery ? (
                        "ارسال کد غیرفعال‌سازی"
                      ) : (
                        "غیرفعال کردن ورود دومرحله‌ای"
                      )
                    ) : setup || challenge ? (
                      "تأیید و فعال‌سازی"
                    ) : sms ? (
                      "ارسال کد تأیید"
                    ) : (
                      "دریافت کد اتصال"
                    )}
                  </button>
                  {(setup || challenge) && (
                    <button
                      type="button"
                      className="secondary"
                      disabled={busy}
                      onClick={() => {
                        setSetup(null);
                        setChallenge(null);
                        setCode("");
                        setPassword("");
                        setError("");
                      }}
                    >
                      شروع دوباره
                    </button>
                  )}
                </div>
              </form>
            </>
          )}
        </section>
        <aside className="card security-aside">
          <KeyRound size={26} />
          <h2>یک کلید برای روز مبادا</h2>
          <p>
            با فعال‌سازی ورود دومرحله‌ای، کدهای بازیابی دریافت می‌کنید. اگر
            پیامک نرسید یا تلفن همراه در دسترس نبود، با آن‌ها وارد شوید.
          </p>
          <hr />
          <p>شماره همراه حساب شما</p>
          <strong dir="ltr">{user!.mobileNumber}</strong>
          <p className="muted">
            برای اصلاح مشخصات، با مدیر فروشگاه تماس بگیرید.
          </p>
        </aside>
      </div>
    </>
  );
}
