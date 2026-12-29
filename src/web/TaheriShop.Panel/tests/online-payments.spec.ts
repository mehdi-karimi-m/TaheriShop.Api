import { test, expect, type Page } from "@playwright/test";
async function setup(page: Page, enabled = true, pending = false) {
  const calls: any[] = [];
  const item = {
    id: "11111111-1111-1111-1111-111111111111",
    status: "Pending",
    target: "Account",
    amount: "1000",
    createdAtUtc: "2026-12-29T10:00:00Z",
    paymentUrl: "https://api.payping.ir/v3/pay/start/test-code",
    customerName: "مشتری آزمایشی",
  };
  await page.route("**/api/**", async (route) => {
    const r = route.request(),
      path = new URL(r.url()).pathname.replace("/api", "");
    if (path === "/auth/me")
      return route.fulfill({
        json: {
          id: "synthetic",
          firstName: "مشتری",
          lastName: "آزمایشی",
          roles: ["Customer"],
          permissions: [],
          userName: "customer",
          mobileNumber: "+989120000000",
        },
      });
    if (path === "/my/card-receipts")
      return route.fulfill({ json: { items: [], totalCount: 0 } });
    if (path === "/my/receiving-cards") return route.fulfill({ json: [] });
    if (path === "/auth/antiforgery")
      return route.fulfill({ json: { token: "synthetic" } });
    if (path === "/my/online-payments" && r.method() === "POST") {
      calls.push(r.postDataJSON());
      return route.fulfill({ json: { ...item, paymentUrl: null } });
    }
    if (path === "/my/online-payments")
      return route.fulfill({ json: { enabled, items: pending ? [item] : [] } });
    if (path.includes("/my/online-payments/"))
      return route.fulfill({ json: item });
    if (path === "/my/statement")
      return route.fulfill({ json: { balance: "-20000" } });
    if (path === "/my/online-invoices")
      return route.fulfill({
        json: { items: [{ id: "12", outstanding: "10000" }], totalCount: 1 },
      });
    if (path === "/my/installment-plans") return route.fulfill({ json: [] });
    return route.fulfill({ json: {} });
  });
  return calls;
}
test("disabled gateway is visible without offering a real payment", async ({
  page,
}) => {
  await setup(page, false);
  await page.goto("my/online-payments");
  await expect(
    page.getByText("درگاه پرداخت آنلاین هنوز فعال نشده است", { exact: false }),
  ).toBeVisible();
  await expect(
    page.getByRole("button", { name: "پرداخت با پی‌پینگ", exact: true }),
  ).toBeDisabled();
});
test("grouped rial entry submits the raw amount with one durable operation", async ({
  page,
}) => {
  const calls = await setup(page);
  await page.goto("my/online-payments");
  const input = page.getByLabel("مبلغ پرداخت به ریال");
  await input.fill("10000");
  await expect(input).toHaveValue("10,000");
  await page
    .getByRole("button", { name: "پرداخت با پی‌پینگ", exact: true })
    .click();
  await expect.poll(() => calls.length).toBe(1);
  expect(calls[0].amount).toBe("10000");
  expect(calls[0].target).toBe("Account");
  expect(calls[0].operationId).toMatch(/^[a-f0-9-]{36}$/);
});
test("existing pending payment prevents creating another charge", async ({
  page,
}) => {
  await setup(page, true, true);
  await page.goto("my/online-payments");
  await expect(
    page.getByRole("link", { name: "ادامه همان پرداخت در پی‌پینگ" }),
  ).toHaveAttribute("href", "https://api.payping.ir/v3/pay/start/test-code");
  await expect(
    page.getByRole("button", { name: "پرداخت با پی‌پینگ", exact: true }),
  ).toBeDisabled();
  await expect(
    page.getByRole("button", { name: "بررسی نتیجه پرداخت" }),
  ).toBeVisible();
});
