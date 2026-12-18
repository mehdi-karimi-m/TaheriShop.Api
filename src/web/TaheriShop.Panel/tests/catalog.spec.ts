import { test, expect, type Page } from "@playwright/test";
const category = {
  id: "2",
  name: "عطر مردانه",
  slug: "men",
  parentId: null,
  version: "category-version",
};
const product = {
  id: "12",
  name: "عطر آزمایشی",
  slug: "synthetic",
  description: "توضیحات آزمایشی",
  keywords: "عطر، آزمایشی",
  cashPrice: "9007199254740993",
  categories: [category],
  images: [],
  videoUrls: [],
  administration: {
    isPublished: true,
    version: "product-version",
    weeklyPercentage: "0",
    monthlyPercentage: "20",
  },
};
const permissions = [
  "products.view",
  "products.create",
  "products.edit",
  "categories.manage",
  "pricing.manage",
];
async function fixture(page: Page, role = "SuperAdmin", access = permissions) {
  const calls: { path: string; method: string; body: any }[] = [];
  let overrides: any[] = [];
  await page.route("**/api/**", async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname.replace("/api", "");
    const body = request.headers()["content-type"]?.includes("application/json")
      ? request.postDataJSON()
      : undefined;
    calls.push({ path, method: request.method(), body });
    const respond = (json: unknown) => route.fulfill({ json });
    if (path === "/auth/me")
      return respond({
        id: "synthetic",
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
    if (path === "/catalog/categories")
      return respond(
        request.method() === "GET"
          ? [category]
          : { id: "2", version: "new-category-version" },
      );
    if (path === "/catalog/products")
      return respond(
        request.method() === "GET"
          ? { items: [product], page: 1, pageSize: 24, totalCount: 1 }
          : { id: "12", version: "new-product-version" },
      );
    if (path === "/catalog/products/12")
      return respond(
        request.method() === "GET"
          ? product
          : { id: "12", version: "new-product-version" },
      );
    if (path === "/catalog/pricing")
      return respond(
        request.method() === "GET"
          ? {
              maximumWeeks: 4,
              maximumMonths: 4,
              weeklyPercentage: "10",
              monthlyPercentage: "60",
              version: "pricing-version",
            }
          : { version: "new-pricing-version" },
      );
    if (path === "/catalog/pricing-customers")
      return respond([
        {
          id: "42",
          firstName: "مشتری",
          lastName: "آزمایشی",
          mobileNumber: "+989000000002",
        },
      ]);
    if (path === "/catalog/customer-pricing/42") {
      if (request.method() === "PUT")
        overrides = [{ ...body, version: "new-override-version" }];
      return respond(
        request.method() === "GET"
          ? overrides
          : { version: "new-override-version" },
      );
    }
    if (path === "/catalog/images")
      return respond({
        imageId: "image-synthetic",
        url: "data:image/png;base64,iVBORw0KGgo=",
      });
    return route.fulfill({
      status: 404,
      json: { error: "UnexpectedFixtureRequest" },
    });
  });
  return calls;
}
test("product directory preserves large rial amounts and links to the public storefront", async ({
  page,
}) => {
  await fixture(page);
  await page.goto("/panel/catalog/products");
  await expect(
    page.getByRole("heading", { name: "محصولات فروشگاه" }),
  ).toBeVisible();
  await expect(page.getByText("۹٬۰۰۷٬۱۹۹٬۲۵۴٬۷۴۰٬۹۹۳")).toBeVisible();
  await expect(
    page.getByRole("link", { name: "نمایش عمومی", exact: true }),
  ).toHaveAttribute("href", "/products/12/synthetic");
});
test("product creation submits whole rial prices, categories and independent zero rates", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("/panel/catalog/products/new");
  await page.getByLabel("نام محصول", { exact: true }).fill("عطر تازه");
  await page.getByLabel("نشانی خوانای محصول").fill("new-perfume");
  await page.getByLabel("قیمت نقدی به ریال").fill("۱۲۳۴۵");
  await page.getByLabel("درصد افزایش هفتگی").fill("۰");
  await page.getByLabel("درصد افزایش ماهانه").fill("۲۰");
  await page.getByRole("checkbox", { name: "عطر مردانه" }).check();
  await page.getByRole("checkbox", { name: "نمایش عمومی محصول" }).check();
  await page.getByRole("button", { name: "ذخیره محصول", exact: true }).click();
  await expect(page).toHaveURL(/\/panel\/catalog\/products$/);
  const call = calls.find(
    (c) => c.path === "/catalog/products" && c.method === "POST",
  )!;
  expect(call.body.cashPrice).toBe("12345");
  expect(call.body.weeklyPercentage).toBe("0");
  expect(call.body.monthlyPercentage).toBe("20");
  expect(call.body.categoryIds).toEqual(["2"]);
});
test("category is required before submitting a product", async ({ page }) => {
  const calls = await fixture(page);
  await page.goto("/panel/catalog/products/new");
  await page.getByLabel("نام محصول", { exact: true }).fill("عطر تازه");
  await page.getByLabel("نشانی خوانای محصول").fill("new");
  await page.getByLabel("قیمت نقدی به ریال").fill("100");
  await page.getByRole("button", { name: "ذخیره محصول", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText("حداقل یک دسته‌بندی");
  expect(
    calls.some((c) => c.path === "/catalog/products" && c.method === "POST"),
  ).toBeFalsy();
});
test("product edit preserves version and can return a rate to inheritance", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("/panel/catalog/products/12");
  await page.getByLabel("درصد افزایش هفتگی").fill("");
  await page.getByRole("button", { name: "ذخیره محصول", exact: true }).click();
  await expect(page).toHaveURL(/\/panel\/catalog\/products$/);
  const call = calls.find(
    (c) => c.path === "/catalog/products/12" && c.method === "PUT",
  )!;
  expect(call.body.version).toBe("product-version");
  expect(call.body.weeklyPercentage).toBeNull();
  expect(call.body.cashPrice).toBe("9007199254740993");
});
test("operator may change rates but cannot edit installment count limits", async ({
  page,
}) => {
  const calls = await fixture(page, "Operator");
  await page.goto("/panel/catalog/pricing");
  await expect(page.getByLabel("حداکثر اقساط هفتگی")).toBeDisabled();
  await expect(page.getByLabel("حداکثر اقساط ماهانه")).toBeDisabled();
  await page.getByLabel("درصد افزایش هفتگی", { exact: true }).fill("15");
  await page.getByRole("button", { name: "ذخیره تنظیمات عمومی" }).click();
  await expect(
    page.getByText("تنظیمات عمومی قیمت‌گذاری ذخیره شد."),
  ).toBeVisible();
  expect(
    calls.find((c) => c.path === "/catalog/pricing" && c.method === "PUT")!.body
      .weeklyPercentage,
  ).toBe("15");
});
test("customer-product override is saved independently for weekly and monthly rates", async ({
  page,
}) => {
  const calls = await fixture(page);
  await page.goto("/panel/catalog/pricing?customerId=42");
  await page.getByLabel("دامنه درصد اختصاصی").selectOption("12");
  await page.getByLabel("درصد افزایش هفتگی", { exact: true }).nth(1).fill("0");
  await page
    .getByLabel("درصد افزایش ماهانه", { exact: true })
    .nth(1)
    .fill("12");
  await page.getByRole("button", { name: "ذخیره درصد اختصاصی" }).click();
  await expect(page.getByText("درصد اختصاصی مشتری ذخیره شد.")).toBeVisible();
  const call = calls.find(
    (c) => c.path === "/catalog/customer-pricing/42" && c.method === "PUT",
  )!;
  expect(call.body.productId).toBe("12");
  expect(call.body.weeklyPercentage).toBe("0");
  expect(call.body.monthlyPercentage).toBe("12");
});
test("customer cannot open administrative catalog pages", async ({ page }) => {
  const calls = await fixture(page, "Customer", []);
  await page.goto("/panel/catalog/products");
  await expect(page.getByRole("alert")).toContainText("اجازه مشاهده");
  expect(calls.some((c) => c.path === "/catalog/products")).toBeFalsy();
});
test("mobile product editor fits the viewport and keeps Persian direction", async ({
  page,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await fixture(page);
  await page.goto("/panel/catalog/products/new");
  await expect(page.getByLabel("نام محصول", { exact: true })).toBeVisible();
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBeTruthy();
  expect(await page.locator("html").getAttribute("dir")).toBe("rtl");
  await page.screenshot({
    path: "test-results/mobile-product-editor.png",
    fullPage: true,
  });
});
