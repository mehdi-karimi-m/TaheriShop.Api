import { test, expect, type Page } from "@playwright/test";
const card = {
  id: "11111111-1111-1111-1111-111111111111",
  number: "9999990000000000",
  holder: "صاحب حساب آزمایشی",
  bank: "بانک آزمایشی",
  isActive: true,
  version: "22222222-2222-2222-2222-222222222222",
};
async function setup(page: Page, role = "Customer") {
  const calls: any[] = [];
  let state = "Pending";
  await page.route("**/api/**", async (route) => {
    const r = route.request(),
      path = new URL(r.url()).pathname.replace("/api", "");
    if (path === "/auth/me")
      return route.fulfill({
        json: {
          id: "synthetic",
          firstName: "کاربر",
          lastName: "آزمایشی",
          roles: [role],
          permissions:
            role === "Customer"
              ? []
              : ["card-receipts.review", "payments.record"],
          userName: "synthetic",
          mobileNumber: "+989120000000",
        },
      });
    if (path === "/auth/antiforgery")
      return route.fulfill({ json: { token: "synthetic" } });
    if (path === "/admin/receiving-cards") {
      if (r.method() !== "GET") calls.push({ path, body: r.postDataJSON() });
      return route.fulfill({ json: r.method() === "GET" ? [card] : card });
    }
    if (path === "/my/receiving-cards") return route.fulfill({ json: [card] });
    if (path === "/my/online-payments")
      return route.fulfill({ json: { enabled: false, items: [] } });
    if (path === "/my/statement")
      return route.fulfill({ json: { balance: "-20000" } });
    if (path === "/my/online-invoices")
      return route.fulfill({ json: { items: [], totalCount: 0 } });
    if (path === "/my/installment-plans") return route.fulfill({ json: [] });
    if (path.endsWith("/approve") || path.endsWith("/reject")) {
      calls.push({ path, body: r.postDataJSON() });
      state = path.endsWith("/approve") ? "Approved" : "Rejected";
      return route.fulfill({ json: {} });
    }
    if (path === "/finance/card-receipts")
      return route.fulfill({
        json: {
          totalCount: 1,
          items: [
            {
              id: card.id,
              amount: "1000",
              customerName: "مشتری آزمایشی",
              target: "Account",
              destinationNumber: card.number,
              destinationHolder: card.holder,
              destinationBank: card.bank,
              reference: "12345",
              status: state,
              imageUrl: "/api/card-receipts/test/image",
              occurredAtUtc: "2026-12-29T10:00:00Z",
              submittedAtUtc: "2026-12-29T11:00:00Z",
            },
          ],
        },
      });
    if (path === "/my/card-receipts") {
      if (r.method() === "POST") {
        calls.push({ path, body: r.postData() });
        return route.fulfill({ json: { id: card.id, status: "Pending" } });
      }
      return route.fulfill({ json: { items: [], totalCount: 0 } });
    }
    return route.fulfill({ json: {} });
  });
  return calls;
}
test("receiving cards and receipt submission remain available when online gateway is disabled", async ({
  page,
}) => {
  const calls = await setup(page);
  await page.goto("my/online-payments");
  await expect(
    page.getByRole("heading", { name: "کارت‌های معرفی‌شده فروشگاه" }),
  ).toBeVisible();
  await expect(
    page.getByText(`صاحب حساب: ${card.holder}`, { exact: true }),
  ).toBeVisible();
  await page
    .getByRole("combobox", { name: "کارت مقصد", exact: true })
    .selectOption(card.id);
  await page.getByLabel("مبلغ واریزشده به ریال").fill("25000");
  await expect(page.getByLabel("مبلغ واریزشده به ریال")).toHaveValue("25,000");
  await page.getByLabel("شماره پیگیری واریز").fill("12345");
  await page.getByLabel("تصویر رسید؛ حداکثر ۵ مگابایت").setInputFiles({
    name: "receipt.png",
    mimeType: "image/png",
    buffer: Buffer.from([137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4]),
  });
  await page.getByRole("button", { name: "ارسال رسید برای بررسی" }).click();
  await expect.poll(() => calls.length).toBe(1);
  expect(calls[0].body).toContain('"amount":"25000"');
  expect(calls[0].body).toContain('"occurredAtUtc":');
  await expect(
    page.getByText("رسید برای بررسی ارسال شد", { exact: false }),
  ).toBeVisible();
});
test("operator must confirm bank verification before approval", async ({
  page,
}) => {
  const calls = await setup(page, "Operator");
  await page.goto("finance/card-receipts");
  const approve = page.getByRole("button", {
    name: "تأیید دریافت وجه و ثبت واریزی",
  });
  await expect(approve).toBeDisabled();
  await page.getByRole("checkbox").check();
  await approve.click();
  await expect.poll(() => calls.length).toBe(1);
  expect(calls[0].body.confirmedAgainstBank).toBe(true);
});
test("rejection requires a reason and is separate from approval", async ({
  page,
}) => {
  const calls = await setup(page, "Operator");
  await page.goto("finance/card-receipts");
  const reject = page.getByRole("button", { name: "رد رسید با ثبت دلیل" });
  await expect(reject).toBeDisabled();
  await page
    .getByLabel("توضیح بررسی؛ برای رد رسید اجباری است")
    .fill("در گردش بانکی پیدا نشد");
  await reject.click();
  await expect.poll(() => calls.length).toBe(1);
  expect(calls[0].path).toContain("/reject");
});
test("only super administrator can manage receiving cards", async ({
  page,
}) => {
  await setup(page, "Operator");
  await page.goto("admin/receiving-cards");
  await expect(
    page.getByRole("heading", { name: "کارت‌های مقصد واریز" }),
  ).toHaveCount(0);
});
test("super administrator can define the receiving card", async ({ page }) => {
  const calls = await setup(page, "SuperAdmin");
  await page.goto("admin/receiving-cards");
  await page.getByLabel("شماره کارت مقصد", { exact: true }).fill(card.number);
  await page.getByLabel("نام صاحب حساب", { exact: true }).fill(card.holder);
  await page.getByLabel("نام بانک", { exact: true }).fill(card.bank);
  await page.getByRole("button", { name: "ذخیره کارت" }).click();
  await expect.poll(() => calls.length).toBe(1);
  expect(calls[0].body.number).toBe(card.number);
});
