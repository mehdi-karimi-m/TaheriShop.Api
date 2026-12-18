import { useEffect, useState, type FormEvent } from "react";
import { Navigate } from "react-router-dom";
import { ArrowRight, KeyRound, Leaf, ShieldCheck } from "lucide-react";
import { api, message } from "../api";
import { recaptchaToken } from "../recaptcha";
import { useSession } from "../session";
import {
  Brand,
  Busy,
  Field,
  normalizeDigits,
  Notice,
  Password,
  SecurityBadge,
} from "../ui";
import type { Captcha, LoginResult } from "../types";
export function Login() {
  const { user, refresh } = useSession();
  const [captcha, setCaptcha] = useState<Captcha | null>(null);
  const [userName, setUserName] = useState("");
  const [password, setPassword] = useState("");
  const [answer, setAnswer] = useState("");
  const [code, setCode] = useState("");
  const [recovery, setRecovery] = useState(false);
  const [challenge, setChallenge] = useState<LoginResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [loadingCaptcha, setLoadingCaptcha] = useState(false);
  async function loadCaptcha() {
    setLoadingCaptcha(true);
    setCaptcha(null);
    setAnswer("");
    try {
      setCaptcha(await api.get<Captcha>("/auth/captcha"));
    } catch (error) {
      setError(message(error));
    } finally {
      setLoadingCaptcha(false);
    }
  }
  useEffect(() => {
    void loadCaptcha();
  }, []);
  if (user) return <Navigate to="/account" replace />;
  async function submit(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      if (challenge) {
        if (new Date(challenge.expiresAtUtc) <= new Date())
          throw new Error(
            "زمان کد تمام شده است. به مرحله قبل برگردید و دوباره وارد شوید.",
          );
        await api.send("/auth/two-factor", {
          challengeId: challenge.challengeId,
          code: normalizeDigits(code).trim(),
          useRecoveryCode: recovery,
        });
        setCode("");
        await refresh();
      } else {
        if (!captcha)
          throw new Error(
            "تصویر یا سرویس امنیتی آماده نیست. دوباره دریافت کنید.",
          );
        const proof =
          captcha.provider === "InternalImage"
            ? {
                challengeId: captcha.challengeId,
                answer: normalizeDigits(answer),
              }
            : {
                token: await recaptchaToken(
                  captcha.siteKey!,
                  captcha.action ?? "login",
                ),
              };
        const result = await api.send<LoginResult>("/auth/login", {
          userName,
          password,
          captcha: proof,
          useRecoveryCode: recovery,
        });
        setPassword("");
        if (result.status === "TwoFactorRequired") setChallenge(result);
        else await refresh();
      }
    } catch (error) {
      setError(message(error));
      if (!challenge) await loadCaptcha();
    } finally {
      setBusy(false);
    }
  }
  return (
    <main className="login-page">
      <section className="login-story">
        <Brand />
        <div className="story-copy">
          <p className="eyebrow">رابطه‌ای به ماندگاری یک رایحه</p>
          <h1>
            با خیال آسوده،
            <br />
            همیشه در جریان باشید.
          </h1>
          <p>
            ورود به حساب کاربری و مدیریت دسترسی‌های شما در فروشگاه عطر و ادکلن
            طاهری.
          </p>
          <div className="scent-art" aria-hidden="true">
            <div className="orbit orbit-one" />
            <div className="orbit orbit-two" />
            <div className="bottle">
              <div className="bottle-cap" />
              <div className="bottle-label">
                <span>طاهری</span>
                <Leaf size={32} strokeWidth={1} />
                <small>عطرِ آشنایی</small>
              </div>
            </div>
            <div className="art-leaf">
              <Leaf size={115} strokeWidth={0.65} />
            </div>
          </div>
          <div className="story-footer">
            <ShieldCheck size={20} />
            <span>همراه شما، از انتخاب تا تسویه</span>
          </div>
        </div>
      </section>
      <section className="login-form-area">
        <div className="mobile-brand">
          <Brand />
        </div>
        <div className="login-card">
          <SecurityBadge />
          <h2>{challenge ? "تأیید هویت شما" : "خوش آمدید"}</h2>
          <p className="muted">
            {challenge
              ? recovery
                ? "یکی از کدهای بازیابی ذخیره‌شده را وارد کنید."
                : challenge.method === "Sms"
                  ? "کد ارسال‌شده به شماره همراه خود را وارد کنید."
                  : "کد برنامه احراز هویت خود را وارد کنید."
              : "برای ورود، نام کاربری و رمز عبور خود را وارد کنید."}
          </p>
          {error && <Notice>{error}</Notice>}
          <form onSubmit={submit}>
            {!challenge ? (
              <>
                <Field
                  label="نام کاربری"
                  value={userName}
                  onChange={(event) => setUserName(event.target.value)}
                  autoComplete="username"
                  dir="ltr"
                  required
                  maxLength={256}
                />
                <Password
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                  autoComplete="current-password"
                  required
                />
                <div className="captcha-area">
                  {loadingCaptcha ? (
                    <Busy label="در حال دریافت بررسی امنیت…" />
                  ) : captcha?.provider === "InternalImage" ? (
                    <>
                      <div className="captcha-image-row">
                        <img
                          src={captcha.image}
                          alt="تصویر امنیتی؛ ارقام داخل تصویر را در کادر زیر وارد کنید"
                          width="220"
                          height="60"
                        />
                        <button
                          type="button"
                          className="text-button"
                          onClick={() => void loadCaptcha()}
                          disabled={busy}
                        >
                          تصویر جدید
                        </button>
                      </div>
                      <Field
                        label="کد تصویر امنیتی"
                        value={answer}
                        onChange={(event) => setAnswer(event.target.value)}
                        required
                        inputMode="numeric"
                        dir="ltr"
                        autoComplete="off"
                      />
                    </>
                  ) : captcha ? (
                    <p className="captcha-note">
                      <ShieldCheck size={17} />
                      بررسی امنیت به‌صورت خودکار انجام می‌شود.
                    </p>
                  ) : (
                    <button
                      type="button"
                      className="secondary"
                      onClick={() => void loadCaptcha()}
                    >
                      دریافت دوباره بررسی امنیت
                    </button>
                  )}
                </div>
                <label className="check">
                  <input
                    type="checkbox"
                    checked={recovery}
                    onChange={(event) => setRecovery(event.target.checked)}
                  />
                  ورود با کد بازیابی پس از رمز عبور
                </label>
              </>
            ) : (
              <>
                <Field
                  label={recovery ? "کد بازیابی" : "کد تأیید"}
                  value={code}
                  onChange={(event) => setCode(event.target.value)}
                  autoComplete="one-time-code"
                  inputMode={recovery ? "text" : "numeric"}
                  dir="ltr"
                  required
                  autoFocus
                />
                {challenge.method !== "RecoveryCode" && (
                  <label className="check">
                    <input
                      type="checkbox"
                      checked={recovery}
                      onChange={(event) => {
                        setRecovery(event.target.checked);
                        setCode("");
                      }}
                    />
                    استفاده از کد بازیابی
                  </label>
                )}
              </>
            )}
            <button
              className="primary wide"
              disabled={busy || (!challenge && (!captcha || loadingCaptcha))}
            >
              {busy ? (
                <Busy label="در حال بررسی…" />
              ) : (
                <>
                  <KeyRound size={18} />
                  {challenge ? "تأیید و ورود" : "ورود به حساب"}
                </>
              )}
            </button>
            {challenge && (
              <button
                type="button"
                className="text-button wide"
                disabled={busy}
                onClick={() => {
                  setChallenge(null);
                  setCode("");
                  setError("");
                  void loadCaptcha();
                }}
              >
                <ArrowRight size={17} />
                بازگشت به ورود
              </button>
            )}
          </form>
          <p className="login-help">
            برای ایجاد حساب یا دریافت راهنمایی، با مدیر فروشگاه تماس بگیرید.
          </p>
          {captcha?.provider === "GoogleRecaptcha" && (
            <p className="legal">
              محافظت توسط سرویس Google reCAPTCHA انجام می‌شود؛{" "}
              <a
                href="https://policies.google.com/privacy"
                target="_blank"
                rel="noreferrer"
              >
                سیاست حریم خصوصی
              </a>{" "}
              و{" "}
              <a
                href="https://policies.google.com/terms"
                target="_blank"
                rel="noreferrer"
              >
                شرایط استفاده
              </a>{" "}
              اعمال می‌شوند.
            </p>
          )}
        </div>
        <footer className="login-copyright">فروشگاه عطر و ادکلن طاهری</footer>
      </section>
    </main>
  );
}
