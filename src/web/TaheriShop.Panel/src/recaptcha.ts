type Recaptcha = {
  ready: (callback: () => void) => void;
  execute: (key: string, options: { action: string }) => Promise<string>;
};
declare global {
  interface Window {
    grecaptcha?: Recaptcha;
  }
}
let scriptPromise: Promise<void> | undefined;
let loadedKey: string | undefined;
export async function recaptchaToken(
  siteKey: string,
  action: string,
): Promise<string> {
  if (!siteKey)
    throw new Error(
      "سرویس امنیت ورود هنوز تنظیم نشده است. با مدیر سایت تماس بگیرید.",
    );
  if (!scriptPromise || loadedKey !== siteKey) {
    loadedKey = siteKey;
    scriptPromise = new Promise<void>((resolve, reject) => {
      const script = document.createElement("script");
      script.src = `https://www.google.com/recaptcha/api.js?render=${encodeURIComponent(siteKey)}&hl=fa`;
      script.async = true;
      const timer = window.setTimeout(() => {
        script.remove();
        scriptPromise = undefined;
        reject(
          new Error("سرویس بررسی امنیت در دسترس نیست. بعداً دوباره تلاش کنید."),
        );
      }, 12000);
      script.onload = () => {
        clearTimeout(timer);
        resolve();
      };
      script.onerror = () => {
        clearTimeout(timer);
        script.remove();
        scriptPromise = undefined;
        reject(
          new Error("سرویس بررسی امنیت در دسترس نیست. بعداً دوباره تلاش کنید."),
        );
      };
      document.head.appendChild(script);
    });
  }
  await scriptPromise;
  return new Promise((resolve, reject) => {
    const timer = window.setTimeout(
      () => reject(new Error("زمان بررسی امنیت تمام شد. دوباره تلاش کنید.")),
      12000,
    );
    if (!window.grecaptcha) {
      clearTimeout(timer);
      reject(new Error("سرویس بررسی امنیت بارگذاری نشد."));
      return;
    }
    window.grecaptcha.ready(() =>
      window
        .grecaptcha!.execute(siteKey, { action })
        .then(resolve, () =>
          reject(new Error("بررسی امنیت انجام نشد. دوباره تلاش کنید.")),
        )
        .finally(() => clearTimeout(timer)),
    );
  });
}
