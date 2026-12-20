(() => {
  const input = document.querySelector("[data-product-suggestions]");
  if (!input) return;
  const container = document.createElement("div");
  container.className = "autocomplete-field";
  input.before(container);
  container.append(input);
  const list = document.createElement("ul");
  list.id = "product-suggestions";
  list.className = "search-suggestions";
  list.setAttribute("role", "listbox");
  list.hidden = true;
  container.append(list);
  const status = document.createElement("small");
  status.setAttribute("role", "status");
  container.append(status);
  input.setAttribute("role", "combobox");
  input.setAttribute("aria-autocomplete", "list");
  input.setAttribute("aria-controls", list.id);
  input.setAttribute("aria-expanded", "false");
  input.autocomplete = "off";
  let revision = 0,
    timer,
    items = [],
    active = -1,
    composing = false;
  function close() {
    list.hidden = true;
    input.setAttribute("aria-expanded", "false");
    input.removeAttribute("aria-activedescendant");
    active = -1;
  }
  function choose(i) {
    input.value = items[i].label;
    close();
    window.location.assign(items[i].url);
  }
  function search() {
    const current = ++revision;
    clearTimeout(timer);
    close();
    list.replaceChildren();
    status.textContent = "";
    const term = input.value.trim();
    if (composing || Array.from(term).length < 3) return;
    timer = setTimeout(async () => {
      try {
        const response = await fetch(
          `/api/suggestions/products?search=${encodeURIComponent(term)}`,
          { cache: "no-store" },
        );
        if (!response.ok) throw new Error();
        const rows = await response.json();
        if (current !== revision || document.activeElement !== input) return;
        items = rows.slice(0, 10);
        items.forEach((s, i) => {
          const li = document.createElement("li");
          li.id = `product-suggestion-${i}`;
          li.setAttribute("role", "option");
          li.textContent = s.label;
          li.addEventListener("mousedown", (e) => e.preventDefault());
          li.addEventListener("click", () => choose(i));
          list.append(li);
        });
        status.textContent = items.length
          ? `تعداد ${items.length} پیشنهاد موجود است.`
          : "پیشنهادی پیدا نشد.";
        list.hidden = !items.length;
        input.setAttribute("aria-expanded", String(items.length > 0));
      } catch {
        if (current === revision)
          status.textContent =
            "دریافت پیشنهادها ممکن نشد؛ می‌توانید جستجو را ارسال کنید.";
      }
    }, 250);
  }
  input.addEventListener("input", search);
  input.addEventListener("focus", search);
  input.addEventListener("blur", close);
  input.addEventListener("compositionstart", () => {
    composing = true;
  });
  input.addEventListener("compositionend", () => {
    composing = false;
    search();
  });
  input.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      ++revision;
      close();
      return;
    }
    if (list.hidden || !items.length || e.isComposing) return;
    if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      active =
        e.key === "ArrowDown"
          ? (active + 1) % items.length
          : (active <= 0 ? items.length : active) - 1;
      [...list.children].forEach((li, i) =>
        li.setAttribute("aria-selected", String(i === active)),
      );
      input.setAttribute("aria-activedescendant", list.children[active].id);
      list.children[active].scrollIntoView({ block: "nearest" });
    } else if (e.key === "Enter" && active >= 0) {
      e.preventDefault();
      choose(active);
    }
  });
})();
