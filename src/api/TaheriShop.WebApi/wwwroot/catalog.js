(() => {
  const box = document.querySelector("[data-product-id]");
  if (!box) return;
  const form = document.getElementById("quote-form");
  const period = document.getElementById("period");
  const count = document.getElementById("count");
  const result = document.getElementById("quote-result");
  let settings;
  let serial = 0;
  function update() {
    serial++;
    const maximum =
      period.value === "1" ? settings.maximumWeeks : settings.maximumMonths;
    count.max = String(maximum);
    count.value = String(Math.min(Math.max(1, Number(count.value)), maximum));
    document.getElementById("quote-limit").textContent =
      `انتخاب از ۱ تا ${maximum.toLocaleString("fa-IR")} قسط`;
    result.textContent = "";
  }
  fetch("/api/catalog/pricing", {
    credentials: "same-origin",
    cache: "no-store",
  })
    .then(async (response) => {
      if (!response.ok) return;
      settings = await response.json();
      document.getElementById("quote-login").hidden = true;
      form.hidden = false;
      update();
    })
    .catch(() => {
      result.textContent = "دریافت شرایط اقساط ممکن نشد؛ دوباره تلاش کنید.";
    });
  period.addEventListener("change", update);
  count.addEventListener("input", () => {
    serial++;
    result.textContent = "";
  });
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const current = ++serial;
    result.textContent = "در حال محاسبه…";
    try {
      const response = await fetch(
        `/api/catalog/products/${box.dataset.productId}/quote?period=${period.value}&count=${encodeURIComponent(count.value)}`,
        { credentials: "same-origin", cache: "no-store" },
      );
      if (current !== serial) return;
      if (!response.ok) {
        result.textContent =
          response.status === 401
            ? "برای مشاهده قیمت اقساط، دوباره وارد حساب شوید."
            : "محاسبه قیمت ممکن نشد؛ تعداد اقساط را بررسی کنید.";
        return;
      }
      const quote = await response.json();
      if (current !== serial) return;
      result.textContent = quote.available
        ? `قیمت کل اقساط: ${BigInt(quote.total).toLocaleString("fa-IR")} ریال؛ درصد افزایش ${quote.percentage}، تعداد اقساط ${quote.count.toLocaleString("fa-IR")}`
        : "درصد این نوع اقساط هنوز تعیین نشده است؛ با فروشگاه تماس بگیرید.";
    } catch {
      if (current === serial)
        result.textContent = "ارتباط با سرور برقرار نشد؛ دوباره تلاش کنید.";
    }
  });
})();
