export class ApiError extends Error {
  constructor(
    public status: number,
    public payload?: unknown,
  ) {
    super(
      status === 401
        ? "نام کاربری، رمز یا کد تأیید معتبر نیست؛ ممکن است نشست شما پایان یافته باشد."
        : status === 403
          ? "اجازه دسترسی به این بخش را ندارید."
          : status === 404
            ? "اطلاعات درخواستی پیدا نشد. نشانی را بررسی کنید یا با مدیر فروشگاه تماس بگیرید."
            : status === 429
              ? "تعداد درخواست‌ها زیاد است. کمی صبر کنید و دوباره تلاش کنید."
              : status === 503
                ? "سرویس تأیید در دسترس نیست. کمی بعد دوباره تلاش کنید یا از کد بازیابی استفاده کنید."
                : status === 409
                  ? validationMessage(payload)
                  : status === 400
                    ? validationMessage(payload)
                    : "ارتباط با سرور برقرار نشد. دوباره تلاش کنید.",
    );
  }
}
const identityErrors: Record<string, string> = {
  InvalidReceivingCard: "شماره کارت، نام صاحب حساب و بانک را بررسی کنید.",
  DuplicateReceivingCard: "این شماره کارت قبلاً معرفی شده است.",
  ReceivingCardNotFound:
    "کارت مقصد فعال پیدا نشد؛ فهرست کارت‌ها را بازخوانی کنید.",
  ReceivingCardChanged:
    "مشخصات کارت هم‌زمان تغییر کرده است؛ فهرست را بازخوانی کنید.",
  InvalidCardReceipt:
    "مبلغ، تاریخ، شماره پیگیری و مقصد رسید را بررسی کنید؛ تاریخ آینده مجاز نیست.",
  InvalidReceiptImage:
    "تصویر رسید باید JPEG، PNG یا WebP و حداکثر پنج مگابایت باشد.",
  DuplicateCardReceipt:
    "این رسید یا مشخصات واریز قبلاً اعلام یا تأیید شده است؛ از ثبت دوباره خودداری کنید.",
  CardReceiptNotFound: "رسید پیدا نشد.",
  CardReceiptAlreadyReviewed:
    "این رسید قبلاً تعیین تکلیف شده است؛ فهرست را بازخوانی کنید.",
  ReceiptConfirmationRequired:
    "برای تأیید، دریافت بانکی را بررسی و تأیید کنید؛ برای رد، دلیل بنویسید.",
  CardReceiptConflict:
    "بررسی یا ثبت هم‌زمان انجام شده است؛ نتیجه رسید را بازخوانی کنید.",
  GatewayAmountNotRepresentable:
    "مبلغ ریالی با واحد صحیح درگاه قابل ارسال نیست؛ مبلغ را بدون گردکردن با فروشگاه بررسی کنید.",
  OnlinePaymentsDisabled: "درگاه آنلاین هنوز فعال نیست.",
  InvalidOnlinePayment: "مقصد پرداخت یا شناسه درخواست معتبر نیست.",
  OnlineAmountOutsideDebt:
    "مبلغ باید ریال صحیح، مثبت، حداکثر برابر بدهی و در محدوده مجاز درگاه باشد.",
  OnlinePaymentPending:
    "پرداخت باز یا در حال بررسی دارید؛ نتیجه همان پرداخت را پیگیری کنید.",
  OnlinePaymentNeedsReview:
    "این پرداخت نیازمند بررسی مدیر فروشگاه است؛ پرداخت را تکرار نکنید.",
  GatewayVerificationMismatch:
    "اطلاعات درگاه با درخواست منطبق نیست؛ برای پیگیری با فروشگاه تماس بگیرید.",
  OperationIdConflict:
    "شناسه این درخواست قبلاً با اطلاعات متفاوت استفاده شده است؛ نتیجه ثبت قبلی را بررسی کنید.",
  OperationIdRequired: "شناسه ثبت معتبر نیست؛ صفحه را بازخوانی کنید.",
  InvoiceQuoteChanged:
    "قیمت یا مشخصات تغییر کرده است؛ پیش‌نمایش فاکتور را دوباره بررسی کنید.",
  FinancialConflict:
    "ثبت هم‌زمان دیگری انجام شده است؛ با همان درخواست دوباره تلاش کنید.",
  InvalidFinancialDate: "تاریخ باید شمسی معتبر و مربوط به گذشته یا امروز باشد.",
  InvalidFinancialDocument: "مشخصات سند، مبلغ یا دلیل معتبر نیست.",
  InvalidInvoice: "مشخصات ردیف‌های فاکتور یا نوع فروش معتبر نیست.",
  InvalidDiscount: "تخفیف باید معتبر و حداکثر برابر مبلغ فاکتور باشد.",
  OverrideReasonRequired:
    "برای قیمت یا درصد موردی و تخفیف، ثبت دلیل الزامی است.",
  InstallmentRateMissing: "درصد اقساط تعیین نشده است؛ درصد معتبر را ثبت کنید.",
  CustomerNotFound: "مشتری پیدا نشد.",
  ProductNotFound: "یکی از محصولات پیدا نشد.",
  InvoiceNotFound: "فاکتور این مشتری پیدا نشد.",
  DocumentNotFound: "سند مالی پیدا نشد.",
  DocumentAlreadyReversed: "این سند برگشت خورده است یا قابل برگشت نیست.",
  ReplacementRequiresReversedDocument: "ابتدا باید سند اصلی برگشت زده شود.",
  DocumentAlreadyReplaced: "برای این سند قبلاً جایگزین ثبت شده است.",
  CatalogChanged:
    "اطلاعات هم‌زمان تغییر کرده یا نشانی تکراری است؛ اطلاعات را بازخوانی و نشانی را بررسی کنید.",
  InvalidProduct: "مشخصات محصول، مبلغ ریالی، دسته‌ها یا لینک فیلم معتبر نیست.",
  InvalidPercentage: "درصد باید عدد نامنفی با حداکثر هشت رقم اعشار باشد.",
  InvalidCategory: "نام، نشانی یا دسته والد معتبر نیست.",
  CategoryCycle: "دسته نمی‌تواند زیرمجموعه خودش یا یکی از زیردسته‌هایش شود.",
  InvalidProductImage:
    "عکس باید از نوع JPEG، PNG یا WebP و حداکثر ۱۰ مگابایت باشد.",
  ReturnQuantityExceeded: "تعداد مرجوعی از تعداد باقی‌مانده خرید بیشتر است.",
  InvalidReturn: "ردیف و تعداد مرجوعی و دلیل آن را بررسی کنید.",
  ReverseReturnsFirst: "ابتدا مرجوعی‌های این فاکتور را برگشت بزنید.",
  ReverseLatestReturnFirst:
    "برای حفظ مبلغ دقیق مرجوعی، ابتدا آخرین مرجوعی این فاکتور را برگشت بزنید.",
  InvalidInstallmentPlan: "مشخصات برنامه و تاریخ اولین سررسید را بررسی کنید.",
  InstallmentPlanOverlap:
    "برنامه فعال هم‌پوشان وجود دارد؛ ابتدا آن را با حفظ سابقه متوقف کنید.",
  NoDebtToSchedule: "بدهی قابل زمان‌بندی وجود ندارد.",
  InstallmentPlanNotFound: "برنامه اقساط فعال یافت نشد.",
  InstallmentAllocationRequired:
    "برنامه اقساط و روش تخصیص واریزی را انتخاب کنید؛ برای برنامه حساب کلی، مقصد را حساب کلی قرار دهید.",
  InstallmentInvoiceMismatch:
    "مقصد واریزی باید با فاکتور یا حساب کلی برنامه اقساط یکسان باشد.",
  InvalidInstallmentCount: "تعداد اقساط خارج از محدوده مجاز است.",
  PriceOutOfRange: "قیمت محاسبه‌شده از محدوده مبلغ ریالی مجاز بیشتر است.",
  CustomerChanged:
    "اطلاعات این مشتری هم‌زمان تغییر کرده است. پیش از تلاش دوباره، اطلاعات را بازخوانی کنید.",
  DisableSmsBeforeMobileChange:
    "برای تغییر شماره همراه، ابتدا روش دومرحله‌ای پیامکی باید غیرفعال شود.",
  InvalidRialAmount: "مبلغ باید عدد صحیح ریالی و حداکثر بیست رقم باشد.",
  OpeningBalanceReasonRequired:
    "برای مانده غیرصفر، ثبت دلیل اول دوره الزامی است.",
  InvalidStatementRange: "بازه زمانی یا شماره صفحه معتبر نیست.",
  CustomerAccountNotProvisioned:
    "حساب مالی شما هنوز ایجاد نشده است. با مدیر فروشگاه تماس بگیرید.",
  DuplicateMobile: "شماره همراه قبلاً برای حساب دیگری ثبت شده است.",
  DuplicateUserName: "نام کاربری قبلاً استفاده شده است.",
  PasswordTooShort: "رمز عبور باید حداقل هشت کاراکتر باشد.",
  PasswordRequiresDigit: "رمز عبور باید عدد داشته باشد.",
  PasswordRequiresLower: "رمز عبور باید حرف کوچک انگلیسی داشته باشد.",
  PasswordRequiresUpper: "رمز عبور باید حرف بزرگ انگلیسی داشته باشد.",
  PasswordRequiresNonAlphanumeric:
    "رمز عبور باید نشانه‌ای مانند علامت تعجب داشته باشد.",
  InvalidMobile: "شماره همراه معتبر نیست.",
  InvalidCaptcha: "پاسخ تصویر امنیتی معتبر نیست؛ تصویر جدید را وارد کنید.",
  InvalidVerificationCode: "کد تأیید معتبر نیست یا منقضی شده است.",
};
function validationMessage(payload: unknown): string {
  if (Array.isArray(payload)) {
    const messages = payload
      .map((item) => identityErrors[item?.code])
      .filter(Boolean);
    if (messages.length) return [...new Set(messages)].join(" ");
  }
  if (payload && typeof payload === "object" && "error" in payload)
    return (
      identityErrors[String(payload.error)] ??
      "اطلاعات واردشده معتبر نیست. موارد فرم را بررسی کنید."
    );
  return "اطلاعات واردشده معتبر نیست. موارد فرم را بررسی کنید.";
}
async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response;
  try {
    response = await fetch(`/api${path}`, {
      ...init,
      credentials: "same-origin",
      cache: "no-store",
    });
  } catch {
    throw new Error("ارتباط با سرور برقرار نشد. اتصال اینترنت را بررسی کنید.");
  }
  if (!response.ok) {
    const payload = await response.json().catch(() => undefined);
    if (response.status === 401 && path !== "/auth/me")
      window.dispatchEvent(new Event("session-check"));
    throw new ApiError(response.status, payload);
  }
  if (response.status === 204) return undefined as T;
  return response.json();
}
export const api = {
  async form<T = void>(path: string, body: FormData): Promise<T> {
    const { token } = await request<{ token: string }>("/auth/antiforgery");
    return request<T>(path, {
      method: "POST",
      headers: { "X-CSRF-TOKEN": token },
      body,
    });
  },
  async upload<T>(path: string, file: File): Promise<T> {
    const { token } = await request<{ token: string }>("/auth/antiforgery");
    const body = new FormData();
    body.append("file", file);
    return request<T>(path, {
      method: "POST",
      headers: { "X-CSRF-TOKEN": token },
      body,
    });
  },
  get: <T>(path: string) => request<T>(path),
  async send<T = void>(
    path: string,
    body: unknown = {},
    method = "POST",
  ): Promise<T> {
    // Fetch for every mutation so identity transitions never reuse a stale anonymous CSRF token.
    const { token } = await request<{ token: string }>("/auth/antiforgery");
    return request<T>(path, {
      method,
      headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token },
      body: JSON.stringify(body),
    });
  },
};
export const message = (error: unknown) =>
  error instanceof Error ? error.message : "خطایی رخ داد. دوباره تلاش کنید.";
