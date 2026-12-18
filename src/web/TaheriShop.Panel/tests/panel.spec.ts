import { expect, test, type Page, type Locator } from "@playwright/test";
const user = {
  id: "synthetic-user",
  userName: "customer",
  firstName: "کاربر",
  lastName: "آزمایشی",
  mobileNumber: "+989120000001",
  roles: ["Customer"],
  permissions: [],
  twoFactorEnabled: false,
  twoFactorMethod: null,
  twoFactorSuspendedUntilUtc: null,
  twoFactorSuspendedIndefinitely: false,
};
type Recorded = {
  path: string;
  method: string;
  body: Record<string, any>;
  csrf: string | undefined;
};
async function mock(page: Page, role?: string) {
  let signedIn = !!role;
  let twoFactor = false;
  const calls: Recorded[] = [];
  const profile: Record<string, any> = { ...user, roles: [role ?? "Customer"] };
  let settings = {
    captchaProvider: "InternalImage",
    twoFactorSuspendedUntilUtc: null as string | null,
    twoFactorSuspendedIndefinitely: false,
  };
  await page.route("**/api/**", async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname.replace("/api", "");
    const body = request.postDataJSON() ?? {};
    calls.push({
      path,
      method: request.method(),
      body,
      csrf: request.headers()["x-csrf-token"],
    });
    const respond = (data: unknown, status = 200) =>
      route.fulfill({ status, json: data });
    if (path === "/auth/me") return respond(profile, signedIn ? 200 : 401);
    if (path === "/auth/antiforgery")
      return respond({ token: "synthetic-csrf-token" });
    if (path === "/auth/captcha")
      return respond({
        provider: "InternalImage",
        challengeId: "captcha-id",
        image:
          "data:image/svg+xml;base64," +
          Buffer.from(
            '<svg xmlns="http://www.w3.org/2000/svg" width="220" height="60"><rect width="220" height="60" fill="#f4f4ef"/><text x="110" y="40" font-size="32" font-family="monospace" text-anchor="middle" letter-spacing="8">123456</text></svg>',
          ).toString("base64"),
      });
    if (path === "/auth/login") {
      signedIn = true;
      return respond({ status: "SignedIn" });
    }
    if (path === "/auth/logout") {
      signedIn = false;
      return route.fulfill({ status: 204 });
    }
    if (path === "/admin/users" && request.method() === "GET")
      return respond([
        {
          ...user,
          id: "operator-id",
          firstName: "اپراتور",
          lastName: "آزمایشی",
        },
      ]);
    if (path.endsWith("/permissions") && request.method() === "GET")
      return respond({
        roles: ["Operator"],
        catalog: ["invoices.create", "transactions.correct"],
        operatorDefaults: ["invoices.create"],
        overrides: {},
      });
    if (path === "/admin/security" && request.method() === "GET")
      return respond(settings);
    if (path === "/admin/security/audit") return respond([]);
    if (path === "/admin/security/two-factor-suspension") {
      settings = {
        ...settings,
        twoFactorSuspendedUntilUtc: body.untilUtc,
        twoFactorSuspendedIndefinitely: body.indefinitely,
      };
      return route.fulfill({ status: 204 });
    }
    if (path === "/security/two-factor/authenticator/setup")
      return respond({
        sharedKey: "SYNTHETICKEY",
        authenticatorUri:
          "otpauth://totp/Test?secret=JBSWY3DPEHPK3PXP&issuer=Test",
      });
    if (path === "/security/two-factor/sms/send")
      return respond({
        challengeId: "sms-id",
        expiresAtUtc: new Date(Date.now() + 300000).toISOString(),
      });
    if (path.endsWith("/enable")) {
      twoFactor = true;
      profile.twoFactorEnabled = twoFactor;
      profile.twoFactorMethod = path.includes("sms") ? "Sms" : "Authenticator";
      return respond({ recoveryCodes: ["synthetic-one", "synthetic-two"] });
    }
    if (path.endsWith("/disable")) {
      profile.twoFactorEnabled = false;
      profile.twoFactorMethod = null;
      return respond({});
    }
    return route.fulfill({ status: 204 });
  });
  return {
    calls,
    profile,
    signIn: () => {
      signedIn = true;
    },
  };
}
async function fillLogin(page: Page) {
  await page.getByLabel("نام کاربری", { exact: false }).fill("customer");
  await page.getByLabel("رمز عبور", { exact: true }).fill("Synthetic-pass1!");
  await page.getByLabel("کد تصویر امنیتی").fill("۱۲۳۴۵۶");
}
async function proof(page: Page | Locator) {
  await page.getByLabel("دلیل تغییر").fill("بررسی آزمایشی");
  await page.getByLabel("رمز عبور خودتان برای تأیید").fill("Synthetic-pass1!");
}
test("password login normalizes CAPTCHA digits, uses CSRF, and logs out without browser storage", async ({
  page,
}) => {
  const { calls } = await mock(page);
  await page.goto("login");
  await fillLogin(page);
  await page.getByRole("button", { name: "ورود به حساب", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "سلام کاربر، خوش آمدید" }),
  ).toBeVisible();
  const login = calls.find((call) => call.path === "/auth/login")!;
  expect(login.body.captcha.answer).toBe("123456");
  expect(login.csrf).toBe("synthetic-csrf-token");
  expect(
    await page.evaluate(() => [localStorage.length, sessionStorage.length]),
  ).toEqual([0, 0]);
  await page.getByRole("button", { name: "خروج از حساب" }).click();
  await expect(page).toHaveURL(/login$/);
});
test("MFA challenge keeps the panel hidden and supports recovery completion", async ({
  page,
}) => {
  const { calls, signIn } = await mock(page);
  await page.route("**/api/auth/login", (route) =>
    route.fulfill({
      json: {
        status: "TwoFactorRequired",
        challengeId: "login-id",
        method: "Sms",
        expiresAtUtc: new Date(Date.now() + 300000).toISOString(),
      },
    }),
  );
  await page.route("**/api/auth/two-factor", async (route) => {
    calls.push({
      path: "/auth/two-factor",
      method: "POST",
      body: route.request().postDataJSON(),
      csrf: undefined,
    });
    signIn();
    await route.fulfill({ json: { status: "SignedIn" } });
  });
  await page.goto("login");
  await fillLogin(page);
  await page.getByRole("button", { name: "ورود به حساب", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "تأیید هویت شما" }),
  ).toBeVisible();
  await expect(page.getByText("حساب من", { exact: true })).toHaveCount(0);
  await page.getByLabel("استفاده از کد بازیابی", { exact: true }).check();
  await page
    .getByLabel("کد بازیابی", { exact: true })
    .fill("synthetic-recovery");
  await page.getByRole("button", { name: "تأیید و ورود", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "سلام کاربر، خوش آمدید" }),
  ).toBeVisible();
  await expect
    .poll(() => calls.filter((call) => call.path === "/auth/two-factor").length)
    .toBe(1);
  expect(
    calls.find((call) => call.path === "/auth/two-factor")!.body
      .useRecoveryCode,
  ).toBe(true);
});
test("CAPTCHA failure obtains a new single-use image and announces the error", async ({
  page,
}) => {
  const { calls } = await mock(page);
  await page.route("**/api/auth/login", (route) =>
    route.fulfill({ status: 400, json: { error: "InvalidCaptcha" } }),
  );
  await page.goto("login");
  await fillLogin(page);
  const before = calls.filter((call) => call.path === "/auth/captcha").length;
  await page.getByRole("button", { name: "ورود به حساب", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText(
    "پاسخ تصویر امنیتی معتبر نیست",
  );
  await expect
    .poll(() => calls.filter((call) => call.path === "/auth/captcha").length)
    .toBeGreaterThan(before);
  await expect(page.getByLabel("کد تصویر امنیتی")).toHaveValue("");
});
test("Google service outage fails closed", async ({ page }) => {
  const { calls } = await mock(page);
  await page.route("**/api/auth/captcha", (route) =>
    route.fulfill({
      json: {
        provider: "GoogleRecaptcha",
        siteKey: "synthetic-site-key",
        action: "login",
      },
    }),
  );
  await page.route("https://www.google.com/recaptcha/**", (route) =>
    route.abort(),
  );
  await page.goto("login");
  await page.getByLabel("نام کاربری").fill("customer");
  await page.getByLabel("رمز عبور", { exact: true }).fill("Synthetic-pass1!");
  await page.getByRole("button", { name: "ورود به حساب", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText(
    "سرویس بررسی امنیت در دسترس نیست",
  );
  expect(calls.filter((call) => call.path === "/auth/login")).toHaveLength(0);
});
for (const role of ["Customer", "Operator"])
  test(`${role} cannot navigate directly to user administration`, async ({
    page,
  }) => {
    const { calls } = await mock(page, role);
    await page.goto("admin/users");
    await expect(
      page.getByRole("heading", { name: "دسترسی محدود است" }),
    ).toBeVisible();
    await expect(
      page.getByRole("link", { name: "مدیریت کاربران", exact: true }),
    ).toHaveCount(0);
    expect(calls.filter((call) => call.path.startsWith("/admin"))).toHaveLength(
      0,
    );
  });
test("administrator creates a user with mandatory profile and optional empty values", async ({
  page,
}) => {
  const { calls } = await mock(page, "SuperAdmin");
  await page.goto("admin/users");
  await page.getByRole("button", { name: "کاربر جدید" }).click();
  await page.getByLabel("نام", { exact: true }).fill("کاربر");
  await page.getByLabel("نام خانوادگی", { exact: true }).fill("جدید");
  await page.getByLabel("شماره همراه", { exact: true }).fill("۰۹۱۲۰۰۰۰۰۰۰۲");
  await page.getByLabel("نام کاربری").fill("synthetic-new");
  await page.getByLabel("رمز عبور اولیه").fill("Synthetic-pass1!");
  await page.getByLabel("نقش کاربر").selectOption("Operator");
  await page.getByRole("button", { name: "ایجاد حساب", exact: true }).click();
  await expect
    .poll(
      () =>
        calls.filter(
          (call) => call.path === "/admin/users" && call.method === "POST",
        ).length,
    )
    .toBe(1);
  const created = calls.find(
    (call) => call.path === "/admin/users" && call.method === "POST",
  )!;
  expect(created.body.profile).toMatchObject({
    firstName: "کاربر",
    lastName: "جدید",
    mobileNumber: "091200000002",
    email: null,
  });
  expect(created.body.role).toBe("Operator");
  expect(created.csrf).toBeTruthy();
});
test("operator permission overrides allow both grant and explicit denial", async ({
  page,
}) => {
  const { calls } = await mock(page, "SuperAdmin");
  await page.goto("admin/users");
  await page.getByRole("button", { name: "تنظیمات اپراتور آزمایشی" }).click();
  await page.getByLabel("ثبت فاکتور", { exact: true }).selectOption("false");
  await page.getByLabel("ثبت اصلاحیه حساب").selectOption("true");
  const section = page
    .locator("section")
    .filter({
      has: page.getByRole("heading", {
        name: "دسترسی‌های اپراتور",
        exact: true,
      }),
    })
    .last();
  await proof(section);
  await page.getByRole("button", { name: "ذخیره دسترسی‌ها" }).click();
  await expect(page.getByRole("status")).toContainText(
    "دسترسی‌های اپراتور ذخیره شد",
  );
  expect(
    calls.find(
      (call) => call.path.endsWith("/permissions") && call.method === "PUT",
    )!.body.overrides,
  ).toEqual({ "invoices.create": false, "transactions.correct": true });
});
test("global suspension supports timed, manual and resume modes with explicit UTC serialization", async ({
  page,
}) => {
  const { calls } = await mock(page, "SuperAdmin");
  await page.goto("admin/security");
  const section = page
    .locator("section")
    .filter({
      has: page.getByRole("heading", {
        name: "اجرای ورود دومرحله‌ای همه کاربران",
      }),
    })
    .last();
  await section.getByLabel("نوع تغییر").selectOption("timed");
  await section
    .getByLabel("زمان پایان (شمسی، به وقت تهران)", { exact: true })
    .fill("۱۴۷۸/۰۹/۲۸ ۱۲:۰۰");
  await proof(section);
  await section.getByRole("button", { name: "ثبت تعلیق" }).click();
  await expect(section.getByRole("status")).toContainText("ذخیره شد");
  const timed = calls.find(
    (call) => call.path === "/admin/security/two-factor-suspension",
  )!;
  expect(timed.body.untilUtc).toMatch(/Z$/);
  expect(timed.body.indefinitely).toBe(false);
  await section.getByLabel("نوع تغییر").selectOption("manual");
  await proof(section);
  await section.getByRole("button", { name: "ثبت تعلیق" }).click();
  await expect(
    section.getByText("وضعیت فعلی: تعلیق تا فعال‌سازی دستی"),
  ).toBeVisible();
  await section.getByLabel("نوع تغییر").selectOption("resume");
  await proof(section);
  await section
    .getByRole("button", { name: "فعال‌سازی دوباره", exact: true })
    .click();
  await expect(section.getByText("وضعیت فعلی: بدون تعلیق")).toBeVisible();
  expect(
    calls
      .filter((call) => call.path === "/admin/security/two-factor-suspension")
      .at(-1)!.body,
  ).toMatchObject({ untilUtc: null, indefinitely: false });
});
test("administrator can select the internal CAPTCHA", async ({ page }) => {
  const { calls } = await mock(page, "SuperAdmin");
  await page.goto("admin/security");
  const section = page
    .locator("section")
    .filter({
      has: page.getByRole("heading", { name: "بررسی امنیت ورود", exact: true }),
    })
    .last();
  await section
    .getByLabel("روش بررسی امنیت", { exact: true })
    .selectOption("InternalImage");
  await proof(section);
  await section.getByRole("button", { name: "ذخیره روش بررسی" }).click();
  await expect(section.getByRole("status")).toContainText("تغییر کرد");
  expect(
    calls.find((call) => call.path === "/admin/security/captcha")!.body
      .provider,
  ).toBe("InternalImage");
});
test("authenticator enrollment renders a local QR and reveals downloadable recovery codes once", async ({
  page,
}) => {
  await mock(page, "Customer");
  await page.goto("security");
  await page.getByLabel("رمز عبور فعلی").fill("Synthetic-pass1!");
  await page.getByRole("button", { name: "دریافت کد اتصال" }).click();
  await expect(page.getByText("SYNTHETICKEY")).toBeVisible();
  await expect(page.locator(".qr-image svg")).toBeVisible();
  await page.getByLabel("کد تأیید", { exact: true }).fill("۱۲۳۴۵۶");
  await page.getByRole("button", { name: "تأیید و فعال‌سازی" }).click();
  await expect(
    page.getByRole("heading", { name: "کدهای بازیابی شما" }),
  ).toBeVisible();
  const downloaded = page.waitForEvent("download");
  await page.getByRole("button", { name: "دانلود کدها" }).click();
  expect((await downloaded).suggestedFilename()).toBe(
    "taherishop-recovery-codes.txt",
  );
  await expect(
    page.getByRole("button", { name: "پایان تنظیمات" }),
  ).toBeDisabled();
  await page.getByLabel("کدها را در جای امن ذخیره کردم.").check();
  await page.getByRole("button", { name: "پایان تنظیمات" }).click();
  await expect(page.getByText("synthetic-one")).toHaveCount(0);
});
test("SMS enrollment uses the bound challenge and recovery can disable enrollment", async ({
  page,
}) => {
  const { calls } = await mock(page, "Customer");
  await page.goto("security");
  await page
    .getByRole("button", { name: "پیامک ارسال کد به شماره همراه شما" })
    .click();
  await page.getByLabel("رمز عبور فعلی").fill("Synthetic-pass1!");
  await page
    .getByRole("button", { name: "ارسال کد تأیید", exact: true })
    .click();
  await page.getByLabel("کد تأیید", { exact: true }).fill("123456");
  await page.getByRole("button", { name: "تأیید و فعال‌سازی" }).click();
  await expect(
    page.getByRole("heading", { name: "کدهای بازیابی شما" }),
  ).toBeVisible();
  expect(
    calls.find((call) => call.path.endsWith("/sms/enable"))!.body.challengeId,
  ).toBe("sms-id");
  await page.getByLabel("کدها را در جای امن ذخیره کردم.").check();
  await page.getByRole("button", { name: "پایان تنظیمات" }).click();
  await page.getByLabel("استفاده از کد بازیابی برای غیرفعال کردن").check();
  await page.getByLabel("رمز عبور فعلی").fill("Synthetic-pass1!");
  await page.getByLabel("کد بازیابی", { exact: true }).fill("synthetic-one");
  await page
    .getByRole("button", { name: "غیرفعال کردن ورود دومرحله‌ای", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("غیرفعال شد");
  expect(
    calls.find((call) => call.path.endsWith("/disable"))!.body.useRecoveryCode,
  ).toBe(true);
});
test("mobile RTL panel has no horizontal page overflow and a working navigation drawer", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await mock(page, "SuperAdmin");
  await page.goto("account");
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.getByRole("button", { name: "باز کردن منو" }).click();
  await page.getByRole("link", { name: "مدیریت کاربران", exact: true }).click();
  await expect(page).toHaveURL(/admin\/users$/);
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await expect(page.locator(".sidebar")).not.toHaveClass(/open/);
  await page.screenshot({
    path: "test-results/mobile-users.png",
    fullPage: true,
    animations: "disabled",
  });
});

test("visual review captures desktop login and administrator profile", async ({
  page,
}) => {
  await mock(page);
  await page.goto("login");
  await expect(page.getByRole("heading", { name: "خوش آمدید" })).toBeVisible();
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({
    path: "test-results/desktop-login.png",
    fullPage: true,
    animations: "disabled",
  });
  await fillLogin(page);
  await page.getByRole("button", { name: "ورود به حساب", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "سلام کاربر، خوش آمدید" }),
  ).toBeVisible();
  await page.screenshot({
    path: "test-results/desktop-profile.png",
    fullPage: true,
    animations: "disabled",
  });
});

test("Persian datetime calendar keeps year editing focus and submits the selected Tehran time", async ({
  page,
}) => {
  const { calls } = await mock(page, "SuperAdmin");
  await page.goto("admin/security");
  const section = page
    .locator("section")
    .filter({
      has: page.getByRole("heading", {
        name: "اجرای ورود دومرحله‌ای همه کاربران",
      }),
    })
    .last();
  await section
    .getByRole("button", {
      name: "باز کردن تقویم زمان پایان (شمسی، به وقت تهران)",
      exact: true,
    })
    .click();
  const dialog = page.getByRole("dialog", {
    name: "تقویم شمسی زمان پایان (شمسی، به وقت تهران)",
    exact: true,
  });
  await dialog.getByLabel("ماه شمسی", { exact: true }).selectOption("1");
  const year = dialog.getByLabel("سال شمسی", { exact: true });
  await year.fill("۱۴۷۸");
  await expect(year).toBeFocused();
  await dialog
    .getByRole("button", { name: "روز ۱ فروردین ۱۴۷۸", exact: true })
    .click();
  await dialog.getByLabel("ساعت به وقت تهران", { exact: true }).fill("۱۴:۳۰");
  await dialog
    .getByRole("button", { name: "تأیید تاریخ", exact: true })
    .click();
  await expect(
    section.getByLabel("زمان پایان (شمسی، به وقت تهران)", { exact: true }),
  ).toHaveValue("۱۴۷۸/۰۱/۰۱ ۱۴:۳۰");
  await proof(section);
  await section.getByRole("button", { name: "ثبت تعلیق", exact: true }).click();
  await expect(section.getByRole("status")).toContainText("ذخیره شد");
  const call = calls.find(
    (c) => c.path === "/admin/security/two-factor-suspension",
  )!;
  expect(call.body.untilUtc).toMatch(/^2099-03-\d\dT11:00:00.000Z$/);
});
