import { test, expect, type Page } from "@playwright/test";
const profile = {
  firstName: "مشتری",
  lastName: "آزمایشی",
  mobileNumber: "+989000000002",
  email: "",
  address: "نشانی آزمایشی",
  landlineNumber: "",
};
const customer = {
  id: "42",
  userName: "synthetic-customer",
  profile,
  version: "version-one",
  isActive: true,
  createdAtUtc: "2026-12-18T12:00:00Z",
  openingBalanceReason: "مانده آزمایشی",
  twoFactorEnabled: false,
  twoFactorMethod: null,
};
const ledger = {
  openingBalance: "-9007199254740793",
  balance: "-9007199254740993",
  status: "Debtor",
  totalCredits: "200",
  totalDebits: "400",
  totalCount: 2,
  pageSize: 50,
  entries: [
    {
      id: "tx-one",
      sequence: "1",
      type: "Withdrawal",
      amount: "-400",
      balanceAfter: "-9007199254741193",
      occurredOn: "2026-12-18T12:00:00Z",
    },
    {
      id: "tx-two",
      sequence: "2",
      type: "Deposit",
      amount: "200",
      balanceAfter: "-9007199254740993",
      occurredOn: "2026-12-17T12:00:00Z",
    },
  ],
};
async function fixture(
  page: Page,
  role = "SuperAdmin",
  permissions = ["customers.manage", "customer-accounts.view"],
) {
  const calls: { path: string; query: string; method: string; body: any }[] =
    [];
  let current = structuredClone(customer);
  await page.route("**/api/**", async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.replace("/api", "");
    const body = request.postDataJSON();
    calls.push({ path, query: url.search, method: request.method(), body });
    const respond = (json: unknown) => route.fulfill({ json });
    if (path === "/auth/me")
      return respond({
        id: "synthetic-user",
        userName: "preview",
        ...profile,
        roles: [role],
        permissions,
        twoFactorEnabled: false,
        twoFactorMethod: null,
      });
    if (path === "/auth/antiforgery")
      return respond({ token: "synthetic-csrf" });
    if (path === "/customers" && request.method() === "GET")
      return respond({
        items: [
          {
            id: "42",
            ...profile,
            userName: current.userName,
            isActive: current.isActive,
            balance: permissions.includes("customer-accounts.view")
              ? ledger.balance
              : null,
            balanceStatus: "Debtor",
          },
        ],
        totalCount: 1,
        pageSize: 50,
        canViewAccounts: permissions.includes("customer-accounts.view"),
      });
    if (path === "/customers" && request.method() === "POST")
      return route.fulfill({ status: 201, json: { id: "42" } });
    if (path === "/customers/42" && request.method() === "GET")
      return respond(current);
    if (path === "/customers/42/status") {
      current = { ...current, isActive: body.isActive, version: "version-two" };
      return respond({ version: current.version });
    }
    if (path === "/customers/42" && request.method() === "PUT") {
      current = { ...current, profile: body.profile, version: "version-two" };
      return respond({ version: current.version });
    }
    if (path.endsWith("/statement")) return respond(ledger);
    return route.fulfill({ status: 404 });
  });
  return calls;
}
test("directory preserves large rial amounts and opens the customer statement", async ({
  page,
}) => {
  await fixture(page);
  await page.goto("customers");
  await expect(
    page.getByText("−۹٬۰۰۷٬۱۹۹٬۲۵۴٬۷۴۰٬۹۹۳", { exact: true }),
  ).toBeVisible();
  await page.getByRole("link", { name: "مشاهده مشتری", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "گردش حساب", exact: true }),
  ).toBeVisible();
  const rows = page.locator(".statement-section tbody tr");
  await expect(rows).toHaveCount(2);
  await expect(rows.first()).toContainText("tx-one");
  await expect(rows.nth(1)).toContainText("tx-two");
  await expect(
    page
      .locator(".balance-cards")
      .getByText("۹٬۰۰۷٬۱۹۹٬۲۵۴٬۷۴۰٬۹۹۳", { exact: false }),
  ).toBeVisible();
});
test("new customer creates a signed integer opening balance and normalized mobile", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("customers/new");
  await page.getByLabel("نام", { exact: true }).fill("مشتری");
  await page.getByLabel("نام خانوادگی", { exact: true }).fill("جدید");
  await page.getByLabel("شماره همراه", { exact: true }).fill("۰۹۰۰۰۰۰۰۰۰۰۲");
  await page.getByLabel("نام کاربری", { exact: true }).fill("synthetic-new");
  await page.getByLabel("رمز عبور اولیه").fill("Synthetic-pass1!");
  await page.getByLabel("مبلغ اول دوره (ریال)").fill("۱۰۰٬۰۰۰");
  await page.getByLabel("نوع مانده اول دوره").selectOption("debt");
  await page
    .getByLabel("دلیل مانده اول دوره")
    .fill("مانده آزمایشی با تأیید مدیر");
  await page.getByRole("button", { name: "ایجاد مشتری و حساب" }).click();
  await expect(page).toHaveURL(/customers\/42$/);
  const created = calls.find(
    (call) => call.path === "/customers" && call.method === "POST",
  )!.body;
  expect(created.openingBalance).toBe("-100000");
  expect(created.profile.mobileNumber).toBe("090000000002");
  expect(created.openingBalanceReason).toBeTruthy();
});
test("operator views accounts but cannot create or edit customer profiles", async ({
  page,
}) => {
  await fixture(page, "Operator", ["customer-accounts.view"]);
  await page.goto("customers");
  await expect(page.getByRole("button", { name: "مشتری جدید" })).toHaveCount(0);
  await page.getByRole("link", { name: "مشاهده مشتری", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "گردش حساب", exact: true }),
  ).toBeVisible();
  await expect(page.getByRole("button", { name: "ویرایش مشخصات" })).toHaveCount(
    0,
  );
});
test("profile management without account-view permission never requests financial history", async ({
  page,
}) => {
  const calls = await fixture(page, "Operator", ["customers.manage"]);
  await page.goto("customers/42");
  await expect(
    page.getByRole("button", { name: "ویرایش مشخصات" }),
  ).toBeVisible();
  await expect(
    page.getByRole("heading", { name: "گردش حساب", exact: true }),
  ).toHaveCount(0);
  expect(calls.filter((call) => call.path.endsWith("/statement"))).toHaveLength(
    0,
  );
});
test("profile edit and deactivation retain the concurrency version and reason", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("customers/42");
  await page.getByRole("button", { name: "ویرایش مشخصات" }).click();
  await page.getByLabel("نام", { exact: true }).fill("مشتری ویرایش‌شده");
  await page.getByLabel("دلیل ویرایش مشخصات").fill("اصلاح اطلاعات تماس");
  await page.getByRole("button", { name: "ذخیره مشخصات" }).click();
  await expect(
    page.getByRole("heading", {
      name: "مشتری ویرایش‌شده آزمایشی",
      exact: true,
    }),
  ).toBeVisible();
  expect(
    calls.find(
      (call) => call.path === "/customers/42" && call.method === "PUT",
    )!.body.version,
  ).toBe("version-one");
  await page.getByText("غیرفعال‌سازی مشتری", { exact: true }).click();
  await page.getByLabel("دلیل تغییر وضعیت").fill("توقف فعالیت آزمایشی");
  await page
    .getByRole("button", { name: "غیرفعال کردن مشتری", exact: true })
    .click();
  await expect(page.getByText("غیرفعال؛ ورود بسته است")).toBeVisible();
  expect(
    calls.find((call) => call.path.endsWith("/status"))!.body,
  ).toMatchObject({
    version: "version-two",
    isActive: false,
    reason: "توقف فعالیت آزمایشی",
  });
});
test("date filter uses UTC boundaries while keeping server balance snapshots", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("customers/42");
  await expect(page.locator(".statement-section tbody tr")).toHaveCount(2);
  await page.getByLabel("از تاریخ (شمسی)", { exact: true }).fill("۱۴۰۵/۰۹/۲۶");
  await page
    .getByLabel("تا تاریخ (شمسی، شامل این روز)", { exact: true })
    .fill("۱۴۰۵/۰۹/۲۷");
  await page.getByRole("button", { name: "اعمال بازه" }).click();
  await expect
    .poll(
      () =>
        calls.filter(
          (call) =>
            call.path.endsWith("/statement") && call.query.includes("fromUtc"),
        ).length,
    )
    .toBeGreaterThan(0);
  const params = new URLSearchParams(
    calls.filter((call) => call.path.endsWith("/statement")).at(-1)!.query,
  );
  expect(params.get("fromUtc")).toMatch(/Z$/);
  expect(params.get("untilUtc")).toMatch(/Z$/);
  await expect(
    page.getByText("۹٬۰۰۷٬۱۹۹٬۲۵۴٬۷۴۱٬۱۹۳", { exact: true }),
  ).toBeVisible();
});
test("customer statement uses the authenticated owner endpoint, not a supplied customer id", async ({
  page,
}) => {
  const calls = await fixture(page, "Customer", []);
  await page.goto("my/statement?customerId=999");
  await expect(
    page.getByRole("heading", { name: "وضعیت حساب من", exact: true }),
  ).toBeVisible();
  await expect(page.locator(".statement-section tbody tr")).toHaveCount(2);
  expect(
    calls.filter((call) => call.path.startsWith("/customers")),
  ).toHaveLength(0);
  expect(calls.some((call) => call.path === "/my/statement")).toBe(true);
});
test("mobile customer list and every table cell remain RTL and right-aligned", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await fixture(page);
  await page.goto("customers");
  await expect(page.locator("tbody tr")).toHaveCount(1);
  expect(
    await page
      .locator("th,td")
      .evaluateAll((cells) =>
        cells.every((cell) => getComputedStyle(cell).textAlign === "right"),
      ),
  ).toBe(true);
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  ).toBe(true);
  await page.screenshot({
    path: "test-results/mobile-customers.png",
    fullPage: true,
    animations: "disabled",
  });
});

test("calendar selects a Persian day, supports keyboard navigation and preserves focus", async ({
  page,
}) => {
  await fixture(page);
  await page.goto("customers/42");
  const input = page.getByLabel("از تاریخ (شمسی)", { exact: true });
  await input.fill("۱۴۰۳/۱۲/۲۹");
  await page
    .getByRole("button", {
      name: "باز کردن تقویم از تاریخ (شمسی)",
      exact: true,
    })
    .click();
  const calendar = page.getByRole("dialog", {
    name: "تقویم شمسی از تاریخ (شمسی)",
    exact: true,
  });
  await expect(calendar).toBeVisible();
  await expect(
    calendar.getByRole("button", { name: "روز ۲۹ اسفند ۱۴۰۳", exact: true }),
  ).toBeFocused();
  await page.keyboard.press("ArrowLeft");
  await expect(
    calendar.getByRole("button", { name: "روز ۳۰ اسفند ۱۴۰۳", exact: true }),
  ).toBeFocused();
  await page.keyboard.press("ArrowLeft");
  await expect(
    calendar.getByRole("button", { name: "روز ۱ فروردین ۱۴۰۴", exact: true }),
  ).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(input).toHaveValue("۱۴۰۴/۰۱/۰۱");
  await expect(calendar).not.toBeVisible();
  await expect(
    page.getByRole("button", {
      name: "باز کردن تقویم از تاریخ (شمسی)",
      exact: true,
    }),
  ).toBeFocused();
});
test("invalid non-leap Esfand cannot issue a search request", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("customers/42");
  await expect(page.locator(".statement-section tbody tr")).toHaveCount(2);
  const before = calls.filter((c) => c.path.endsWith("/statement")).length;
  const input = page.getByLabel("از تاریخ (شمسی)", { exact: true });
  await input.fill("۱۴۰۴/۱۲/۳۰");
  await page.getByRole("button", { name: "اعمال بازه" }).click();
  expect(
    await input.evaluate((element: HTMLInputElement) =>
      element.checkValidity(),
    ),
  ).toBeFalsy();
  expect(calls.filter((c) => c.path.endsWith("/statement")).length).toBe(
    before,
  );
});
for (const timezoneId of ["America/Los_Angeles", "Asia/Tokyo"]) {
  test(`Tehran search boundaries do not follow the device timezone ${timezoneId}`, async ({
    browser,
  }) => {
    const context = await browser.newContext({ timezoneId });
    const page = await context.newPage();
    const calls = await fixture(page);
    await page.goto("http://127.0.0.1:5173/panel/customers/42");
    await page
      .getByLabel("از تاریخ (شمسی)", { exact: true })
      .fill("۱۴۰۵/۰۹/۲۷");
    await page
      .getByLabel("تا تاریخ (شمسی، شامل این روز)", { exact: true })
      .fill("۱۴۰۵/۰۹/۲۷");
    await page.getByRole("button", { name: "اعمال بازه" }).click();
    await expect
      .poll(
        () =>
          calls.filter(
            (c) => c.path.endsWith("/statement") && c.query.includes("fromUtc"),
          ).length,
      )
      .toBeGreaterThan(0);
    const params = new URLSearchParams(
      calls.filter((c) => c.path.endsWith("/statement")).at(-1)!.query,
    );
    expect(params.get("fromUtc")).toBe("2026-12-17T20:30:00.000Z");
    expect(params.get("untilUtc")).toBe("2026-12-18T20:30:00.000Z");
    await context.close();
  });
}
test("mobile Persian calendar fits the viewport and Escape closes it", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await fixture(page);
  await page.goto("customers/42");
  await page
    .getByRole("button", {
      name: "باز کردن تقویم از تاریخ (شمسی)",
      exact: true,
    })
    .click();
  const dialog = page.getByRole("dialog", {
    name: "تقویم شمسی از تاریخ (شمسی)",
    exact: true,
  });
  await expect(dialog).toBeVisible();
  const bounds = await dialog.boundingBox();
  expect(bounds!.x).toBeGreaterThanOrEqual(0);
  expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(390);
  await page.screenshot({
    path: "test-results/persian-calendar-mobile.png",
    fullPage: true,
  });
  await page.keyboard.press("Escape");
  await expect(dialog).not.toBeVisible();
});
