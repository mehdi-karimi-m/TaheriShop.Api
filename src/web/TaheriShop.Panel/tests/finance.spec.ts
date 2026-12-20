import { test, expect, type Page } from "@playwright/test";
const permissions = [
  "invoices.create",
  "payments.record",
  "transactions.correct",
  "customer-accounts.view",
];
const invoice = {
  id: "71",
  customerId: "42",
  kind: "Invoice",
  amount: "-100",
  occurredAtUtc: "2026-12-17T20:30:00Z",
  recordedAtUtc: "2026-12-19T10:00:00Z",
  reason: "",
  balanceAfter: "-100",
  reversedById: null,
  replacesDocumentId: null,
  reversesDocumentId: null,
  replacedById: null,
  allocations: [],
  invoiceOutstanding: "100",
  paymentUnallocated: null,
  snapshot: {
    invoice: {
      mode: "Cash",
      count: 1,
      lines: [
        {
          productId: "21",
          productName: "عطر آزمایشی",
          quantity: 1,
          baseCashPrice: "100",
          basePercentage: "0",
          cashPrice: "100",
          percentage: "0",
          unitPrice: "100",
          total: "100",
        },
      ],
      subtotal: "100",
      discountKind: "Amount",
      discountValue: "0",
      discount: "0",
      total: "100",
    },
    customer: {
      name: "مشتری آزمایشی",
      mobile: "+989000000002",
      address: "نشانی آزمایشی",
    },
  },
};
async function fixture(
  page: Page,
  role = "SuperAdmin",
  access = permissions,
  failFirstInvoice = false,
) {
  const calls: { path: string; method: string; body: any }[] = [];
  let current = structuredClone(invoice);
  let invoiceAttempts = 0;
  await page.route("**/api/**", async (route) => {
    const r = route.request();
    const path = new URL(r.url()).pathname.replace("/api", "");
    const body = r.headers()["content-type"]?.includes("application/json")
      ? r.postDataJSON()
      : undefined;
    calls.push({ path, method: r.method(), body });
    const respond = (json: unknown) => route.fulfill({ json });
    if (path === "/auth/me")
      return respond({
        id: "synthetic-user",
        firstName: "مدیر",
        lastName: "آزمایشی",
        userName: "synthetic",
        mobileNumber: "+989000000001",
        roles: [role],
        permissions: access,
        twoFactorEnabled: false,
      });
    if (path === "/auth/antiforgery")
      return respond({ token: "synthetic-csrf" });
    if (path === "/finance/products")
      return respond([{ id: "21", name: "عطر آزمایشی", cashPrice: "100" }]);
    if (path === "/catalog/pricing")
      return respond({ maximumWeeks: 4, maximumMonths: 4 });
    if (path === "/finance/customers")
      return respond([
        { id: "42", name: "مشتری آزمایشی", mobile: "+989000000002" },
      ]);
    if (path === "/finance/invoices/preview")
      return respond({
        snapshot: invoice.snapshot.invoice,
        quoteHash: "synthetic-quote",
      });
    if (path === "/finance/invoices") {
      invoiceAttempts++;
      if (failFirstInvoice && invoiceAttempts === 1)
        return route.fulfill({
          status: 500,
          json: { error: "UnexpectedError" },
        });
      return respond({
        id: "71",
        operationId: body.operationId,
        balanceAfter: "-100",
        replayed: invoiceAttempts > 1,
      });
    }
    if (path === "/finance/payments" || path === "/finance/adjustments")
      return respond({
        id: "72",
        operationId: body.operationId,
        balanceAfter: "100",
        replayed: false,
      });
    if (path === "/finance/reversals") {
      current.reversedById = "73" as any;
      return respond({
        id: "73",
        operationId: body.operationId,
        balanceAfter: "0",
        replayed: false,
      });
    }
    if (path === "/finance/documents/71" || path === "/my/documents/71")
      return respond(current);
    if (path === "/finance/customers/42/invoices")
      return respond({
        items: [{ id: "71", outstanding: "100" }],
        pageSize: 25,
        totalCount: 1,
      });
    if (path === "/finance/customers/42/documents" || path === "/my/documents")
      return respond({ items: [current], pageSize: 25, totalCount: 1 });
    return route.fulfill({
      status: 404,
      json: { error: "UnexpectedFixtureRequest" },
    });
  });
  return calls;
}
async function prepareInvoice(page: Page) {
  await page.goto("/panel/finance/invoices/new?customerId=42");
  await page.getByLabel("افزودن محصول", { exact: true }).selectOption("21");
  await page
    .getByLabel("تاریخ فاکتور (شمسی)", { exact: true })
    .fill("۱۴۰۵/۰۹/۲۷");
  await page
    .getByRole("button", { name: "محاسبه و پیش‌نمایش فاکتور", exact: true })
    .click();
  await expect(
    page.getByRole("heading", { name: "پیش‌نمایش قیمت نهایی", exact: true }),
  ).toBeVisible();
}

test("invoice is previewed then posted with the accepted quote and a stable operation identifier", async ({
  page,
}) => {
  const calls = await fixture(page);
  await prepareInvoice(page);
  await page
    .getByRole("button", { name: "ثبت نهایی فاکتور", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("سند شماره 71 ثبت شد");
  const sent = calls.find(
    (c) => c.path === "/finance/invoices" && c.method === "POST",
  )!.body;
  expect(sent.quoteHash).toBe("synthetic-quote");
  expect(sent.customerId).toBe("42");
  expect(sent.lines[0]).toEqual({
    productId: "21",
    quantity: 1,
    cashPriceOverride: null,
    percentageOverride: null,
  });
  expect(sent.occurredAtUtc).toBe("2026-12-17T20:30:00.000Z");
  await expect(
    page.getByRole("button", { name: "ثبت نهایی فاکتور", exact: true }),
  ).toBeDisabled();
});
test("editing invoice terms invalidates the previously accepted preview", async ({
  page,
}) => {
  await fixture(page);
  await prepareInvoice(page);
  await page
    .getByLabel("شرح و دلیل تغییر قیمت یا تخفیف", { exact: true })
    .fill("قیمت توافقی");
  await expect(
    page.getByRole("button", { name: "ثبت نهایی فاکتور", exact: true }),
  ).toHaveCount(0);
});
test("uncertain invoice result locks edits and retry resends exactly the same payload", async ({
  page,
}) => {
  const calls = await fixture(page, "SuperAdmin", permissions, true);
  await prepareInvoice(page);
  await page
    .getByRole("button", { name: "ثبت نهایی فاکتور", exact: true })
    .click();
  await expect(
    page.getByText("نتیجه ثبت هنوز مشخص نیست.", { exact: false }),
  ).toBeVisible();
  await expect(
    page.getByLabel("تاریخ فاکتور (شمسی)", { exact: true }),
  ).toBeDisabled();
  await page
    .getByRole("button", { name: "تلاش دوباره برای همان ثبت", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("سند شماره 71 ثبت شد");
  const posts = calls.filter(
    (c) => c.path === "/finance/invoices" && c.method === "POST",
  );
  expect(posts).toHaveLength(2);
  expect(posts[0].body).toEqual(posts[1].body);
});
test("payment captures exact integer rials and explicit invoice allocation", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("/panel/finance/payments/new?customerId=42");
  await page
    .getByLabel("مبلغ واریزی به ریال", { exact: true })
    .fill("۹۰۰۷۱۹۹۲۵۴۷۴۰۹۹۳");
  await page.getByLabel("مقصد واریزی", { exact: true }).selectOption("71");
  await page
    .getByRole("button", { name: "ثبت نهایی واریزی", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("ثبت شد");
  const sent = calls.find(
    (c) => c.path === "/finance/payments" && c.method === "POST",
  )!.body;
  expect(sent.amount).toBe("9007199254740993");
  expect(sent.invoiceId).toBe("71");
  await page.getByRole("link", { name: "شروع ثبت جدید", exact: true }).click();
  await expect(
    page.getByLabel("مبلغ واریزی به ریال", { exact: true }),
  ).toHaveValue("");
  await expect(page.getByLabel("انتخاب مشتری", { exact: true })).toHaveValue(
    "",
  );
});
test("operator cannot open corrections while an authorized adjustment preserves its signed direction", async ({
  page,
}) => {
  const calls = await fixture(page, "Operator", [
    "invoices.create",
    "payments.record",
    "customer-accounts.view",
  ]);
  await page.goto("/panel/finance/adjustments/new?customerId=42");
  await expect(page.getByRole("alert")).toContainText(
    "اجازه ثبت اصلاحیه را ندارید",
  );
  expect(calls.some((c) => c.path === "/finance/adjustments")).toBeFalsy();
});
test("authorized debit adjustment and document reversal keep explicit reasons", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("/panel/finance/adjustments/new?customerId=42");
  await page.getByLabel("اثر اصلاحیه", { exact: true }).selectOption("debit");
  await page.getByLabel("مبلغ اصلاحیه به ریال", { exact: true }).fill("۲۰");
  await page.getByLabel("دلیل اصلاحیه", { exact: true }).fill("اصلاح آزمایشی");
  await page
    .getByRole("button", { name: "ثبت نهایی اصلاحیه", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("ثبت شد");
  expect(
    calls.find((c) => c.path === "/finance/adjustments")!.body.signedAmount,
  ).toBe("-20");
  await page.goto("/panel/finance/documents/71");
  await page
    .getByLabel("دلیل برگشت سند", { exact: true })
    .fill("فاکتور اشتباه آزمایشی");
  await page
    .getByRole("button", { name: "ثبت برگشت سند", exact: true })
    .click();
  await expect(
    page.getByRole("link", { name: "ثبت سند جایگزین", exact: true }),
  ).toBeVisible();
  expect(calls.find((c) => c.path === "/finance/reversals")!.body.reason).toBe(
    "فاکتور اشتباه آزمایشی",
  );
});
test("customer reads the owner document endpoint and cannot see posting actions", async ({
  page,
}) => {
  const calls = await fixture(page, "Customer", []);
  await page.goto("/panel/my/documents/71");
  await expect(
    page.getByRole("heading", { name: "فاکتور شماره 71", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByRole("button", { name: "ثبت برگشت سند", exact: true }),
  ).toHaveCount(0);
  expect(calls.some((c) => c.path === "/my/documents/71")).toBeTruthy();
  expect(calls.some((c) => c.path === "/finance/documents/71")).toBeFalsy();
});
test("invoice form and preview fit the mobile RTL viewport", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await fixture(page);
  await prepareInvoice(page);
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  ).toBeTruthy();
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.screenshot({
    path: "test-results/mobile-invoice.png",
    fullPage: true,
  });
});

test("return posts selected invoice quantities with a Persian occurrence date", async ({
  page,
}) => {
  const calls = await fixture(page, "SuperAdmin", [
    ...permissions,
    "returns.manage",
  ]);
  await page.route("**/api/finance/returns", (route) => {
    calls.push({
      path: "/finance/returns",
      method: "POST",
      body: route.request().postDataJSON(),
    });
    return route.fulfill({
      json: { id: "74", balanceAfter: "0", replayed: false },
    });
  });
  await page.goto("/panel/finance/returns/new?invoiceId=71");
  await page
    .getByLabel("تعداد مرجوعی عطر آزمایشی؛ تعداد خرید 1", { exact: true })
    .fill("1");
  await page.getByLabel("تاریخ مرجوعی", { exact: true }).fill("۱۴۰۵/۰۹/۲۷");
  await page.getByLabel("دلیل مرجوعی", { exact: true }).fill("مرجوعی آزمایشی");
  await page
    .getByRole("button", { name: "ثبت نهایی مرجوعی", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("سند شماره 74 ثبت شد");
  const sent = calls.find((c) => c.path === "/finance/returns")!.body;
  expect(sent.lines).toEqual([{ lineIndex: 0, quantity: 1 }]);
  expect(sent.customerId).toBe("42");
  expect(sent.occurredAtUtc).toBe("2026-12-17T20:30:00.000Z");
});

test("installment plan sends Persian calendar components without changing the existing debt", async ({
  page,
}) => {
  const calls = await fixture(page, "SuperAdmin", [
    ...permissions,
    "installments.manage",
  ]);
  await page.route("**/api/finance/customers/42/installment-plans", (route) =>
    route.fulfill({ json: [] }),
  );
  await page.route("**/api/finance/installment-plans", (route) => {
    calls.push({
      path: "/finance/installment-plans",
      method: "POST",
      body: route.request().postDataJSON(),
    });
    return route.fulfill({ json: { id: "synthetic-plan" } });
  });
  await page.goto("/panel/finance/installments?customerId=42&invoiceId=71");
  await page.getByLabel("تعداد اقساط", { exact: true }).fill("3");
  await page.getByLabel("اولین سررسید", { exact: true }).fill("۱۴۰۵/۱۲/۲۹");
  await page
    .getByLabel("دلیل تنظیم برنامه", { exact: true })
    .fill("برنامه آزمایشی");
  await page
    .getByRole("button", { name: "ثبت برنامه اقساط", exact: true })
    .click();
  await expect(
    page.getByRole("status").filter({ hasText: "مانده حساب تغییری نکرد" }),
  ).toBeVisible();
  expect(
    calls.find((c) => c.path === "/finance/installment-plans")!.body,
  ).toMatchObject({
    customerId: "42",
    invoiceId: "71",
    period: "Monthly",
    count: 3,
    firstDueAtUtc: "2027-03-19T20:30:00.000Z",
  });
});

test("customer sees installment dates in Persian and cannot create plans", async ({
  page,
}) => {
  await fixture(page, "Customer", []);
  await page.route("**/api/my/installment-plans", (route) =>
    route.fulfill({
      json: [
        {
          id: "plan",
          invoiceId: "71",
          period: "Monthly",
          principal: "100",
          cancelled: false,
          dues: [
            {
              id: "due",
              number: 1,
              dueAtUtc: "2027-03-20T20:30:00Z",
              amount: "100",
              paid: "20",
              remaining: "80",
              overdue: false,
              payments: [{ documentId: "72", amount: "20" }],
            },
          ],
        },
      ],
    }),
  );
  await page.goto("/panel/my/installments");
  await expect(
    page.getByRole("heading", { name: "اقساط من", exact: true }),
  ).toBeVisible();
  await expect(page.getByRole("cell", { name: /تاریخ/ })).toContainText("۱۴۰۶");
  await expect(
    page.getByRole("button", { name: "ثبت برنامه اقساط" }),
  ).toHaveCount(0);
  await expect(
    page.getByRole("link", { name: "واریزی شماره 72" }),
  ).toHaveAttribute("href", "/panel/my/documents/72");
});

test("uncertain installment creation locks edits and retries the identical request", async ({
  page,
}) => {
  await fixture(page, "SuperAdmin", [...permissions, "installments.manage"]);
  await page.route("**/api/finance/customers/42/installment-plans", (route) =>
    route.fulfill({ json: [] }),
  );
  const requests: any[] = [];
  await page.route("**/api/finance/installment-plans", (route) => {
    requests.push(route.request().postDataJSON());
    return route.fulfill(
      requests.length === 1
        ? { status: 500, json: { error: "UnexpectedError" } }
        : { json: { id: "synthetic-plan" } },
    );
  });
  await page.goto("/panel/finance/installments?customerId=42");
  await page
    .getByLabel("دلیل تنظیم برنامه", { exact: true })
    .fill("برنامه آزمایشی");
  await page
    .getByRole("button", { name: "ثبت برنامه اقساط", exact: true })
    .click();
  await expect(page.getByLabel("تعداد اقساط", { exact: true })).toBeDisabled();
  await page
    .getByRole("button", { name: "تلاش دوباره برای همان برنامه", exact: true })
    .click();
  await expect(
    page.getByRole("status").filter({ hasText: "مانده حساب تغییری نکرد" }),
  ).toBeVisible();
  expect(requests).toHaveLength(2);
  expect(requests[0]).toEqual(requests[1]);
});

test("receipt allocation can select a particular installment", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.route("**/api/finance/customers/42/installment-plans", (route) =>
    route.fulfill({
      json: [
        {
          id: "00000000-0000-0000-0000-000000000001",
          invoiceId: "71",
          cancelled: false,
          dues: [
            {
              id: "00000000-0000-0000-0000-000000000002",
              number: 2,
              remaining: "60",
            },
          ],
        },
      ],
    }),
  );
  await page.goto("/panel/finance/payments/new?customerId=42&invoiceId=71");
  await page.getByLabel("مبلغ واریزی به ریال", { exact: true }).fill("40");
  await page
    .getByLabel("برنامه اقساط", { exact: true })
    .selectOption("00000000-0000-0000-0000-000000000001");
  await page
    .getByLabel("تخصیص قسط", { exact: true })
    .selectOption("00000000-0000-0000-0000-000000000002");
  await page
    .getByRole("button", { name: "ثبت نهایی واریزی", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("ثبت شد");
  expect(calls.find((c) => c.path === "/finance/payments")!.body).toMatchObject(
    {
      installmentPlanId: "00000000-0000-0000-0000-000000000001",
      installmentDueId: "00000000-0000-0000-0000-000000000002",
      invoiceId: "71",
    },
  );
});

test("money inputs group twenty-digit rials and preserve exact raw API values", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("/panel/finance/payments/new?customerId=42");
  const amount = page.getByLabel("مبلغ واریزی به ریال", { exact: true });
  await amount.fill("۱۲۳۴۵۶۷۸۹۰۱۲۳۴۵۶۷۸۹۰");
  await expect(amount).toHaveValue("12,345,678,901,234,567,890");
  await page
    .getByRole("button", { name: "ثبت نهایی واریزی", exact: true })
    .click();
  await expect(page.getByRole("status")).toContainText("ثبت شد");
  expect(calls.find((c) => c.path === "/finance/payments")!.body.amount).toBe(
    "12345678901234567890",
  );
});

test("money grouping keeps middle editing and deletion around separators usable", async ({
  page,
}) => {
  await fixture(page);
  await page.goto("/panel/finance/payments/new?customerId=42");
  const amount = page.getByLabel("مبلغ واریزی به ریال", { exact: true });
  await amount.fill("12345");
  await expect(amount).toHaveValue("12,345");
  await amount.evaluate((el: HTMLInputElement) => el.setSelectionRange(2, 2));
  await amount.press("Delete");
  await expect(amount).toHaveValue("1,245");
  await amount.fill("12345");
  await amount.evaluate((el: HTMLInputElement) => el.setSelectionRange(3, 3));
  await amount.press("Backspace");
  await expect(amount).toHaveValue("1,345");
  await amount.fill("1,234,567");
  await expect(amount).toHaveValue("1,234,567");
});

test("customer suggestions begin at three characters and support ten results and keyboard selection", async ({
  page,
}) => {
  await fixture(page);
  const queries: string[] = [];
  await page.route("**/api/suggestions/finance-customers?**", (route) => {
    queries.push(new URL(route.request().url()).searchParams.get("search")!);
    return route.fulfill({
      json: Array.from({ length: 10 }, (_, i) => ({
        id: String(42 + i),
        label: i === 0 ? "مهرداد مهدوی" : `مهدی آزمایشی ${i}`,
        detail: `synthetic-${i}`,
      })),
    });
  });
  await page.goto("/panel/finance");
  const search = page.getByLabel("جستجوی نام، همراه یا کد مشتری", {
    exact: true,
  });
  await search.fill("مه");
  await page.waitForTimeout(350);
  expect(queries).toHaveLength(0);
  await search.fill("مهد");
  await expect(page.getByRole("option").filter({ hasText: /مهد/ })).toHaveCount(
    10,
  );
  await search.press("ArrowDown");
  await search.press("Enter");
  await expect(page.getByLabel("انتخاب مشتری", { exact: true })).toHaveValue(
    "42",
  );
  await expect(search).toHaveValue("مهرداد مهدوی");
  await expect(page.getByRole("listbox")).toHaveCount(0);
});

test("old suggestion responses never replace newer input and Escape closes the list", async ({
  page,
}) => {
  await fixture(page);
  let release: (() => void) | undefined;
  let firstSeen = false;
  await page.route("**/api/suggestions/finance-customers?**", async (route) => {
    const term = new URL(route.request().url()).searchParams.get("search");
    if (term === "مهد") {
      firstSeen = true;
      await new Promise<void>((resolve) => {
        release = resolve;
      });
      return route.fulfill({ json: [{ id: "42", label: "مهدی قدیمی" }] });
    }
    return route.fulfill({ json: [{ id: "43", label: "مهرداد تازه" }] });
  });
  await page.goto("/panel/finance");
  const search = page.getByLabel("جستجوی نام، همراه یا کد مشتری", {
    exact: true,
  });
  await search.fill("مهد");
  await expect.poll(() => firstSeen).toBeTruthy();
  await search.fill("مهر");
  await expect(page.getByRole("option", { name: "مهرداد تازه" })).toBeVisible();
  release!();
  await expect(page.getByRole("option", { name: "مهدی قدیمی" })).toHaveCount(0);
  await search.press("Escape");
  await expect(page.getByRole("listbox")).toHaveCount(0);
});

test("choosing a product suggestion adds the exact invoice product", async ({
  page,
}) => {
  await fixture(page);
  await page.route("**/api/suggestions/invoice-products?**", (route) =>
    route.fulfill({ json: [{ id: "21", label: "عطر آزمایشی" }] }),
  );
  await page.goto("/panel/finance/invoices/new?customerId=42");
  const search = page.getByLabel("جستجوی محصول فاکتور", { exact: true });
  await search.fill("عطر");
  await page.getByRole("option", { name: "عطر آزمایشی", exact: true }).click();
  await expect(
    page.getByLabel("قیمت نقدی موردی ردیف 1", { exact: true }),
  ).toBeVisible();
});
