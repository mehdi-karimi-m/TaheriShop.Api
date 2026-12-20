import { SearchField } from "../components/SearchField";
import { useEffect, useState, type FormEvent } from "react";
import {
  Link,
  useNavigate,
  useParams,
  useSearchParams,
} from "react-router-dom";
import { api, message } from "../api";
import { useSession } from "../session";
import { Busy, Field, normalizeDigits, Notice, SectionTitle } from "../ui";
import { rial } from "./Customers";

type Category = {
  id: string;
  name: string;
  slug: string;
  parentId: string | null;
  version: string;
};
type Image = { imageId: string; alternativeText: string; url: string };
type Product = {
  id: string;
  name: string;
  slug: string;
  description: string;
  keywords: string;
  cashPrice: string;
  categories: Category[];
  images: Image[];
  videoUrls: string[];
  administration: {
    isPublished: boolean;
    version: string;
    weeklyPercentage: string | null;
    monthlyPercentage: string | null;
  };
};
type ProductPage = {
  items: Product[];
  totalCount: number;
  pageSize: number;
  page: number;
};
type Pricing = {
  maximumWeeks: number;
  maximumMonths: number;
  version: string;
  weeklyPercentage: string | null;
  monthlyPercentage: string | null;
};
type Override = {
  productId: string | null;
  weeklyPercentage: string | null;
  monthlyPercentage: string | null;
  version: string;
};
const emptyVersion = "00000000-0000-0000-0000-000000000000";
function useAccess() {
  const { user } = useSession();
  return (permission: string) => user!.permissions.includes(permission);
}
function CatalogNavigation() {
  const can = useAccess();
  return (
    <nav className="catalog-navigation" aria-label="بخش‌های محصولات">
      {can("products.view") && (
        <Link className="secondary" to="/catalog/products">
          فهرست محصولات
        </Link>
      )}
      {can("categories.manage") && (
        <Link className="secondary" to="/catalog/categories">
          دسته‌بندی‌ها
        </Link>
      )}
      {can("pricing.manage") && (
        <Link className="secondary" to="/catalog/pricing">
          قیمت‌گذاری اقساط
        </Link>
      )}
      <a
        className="secondary"
        href="/products"
        target="_blank"
        rel="noopener noreferrer"
      >
        مشاهده فروشگاه
      </a>
    </nav>
  );
}
function RateFields({
  weekly,
  monthly,
  setWeekly,
  setMonthly,
  disabled = false,
  hint = "مقدار خالی یعنی ارث‌بری؛ صفر یعنی بدون افزایش قیمت.",
}: {
  weekly: string;
  monthly: string;
  setWeekly: (s: string) => void;
  setMonthly: (s: string) => void;
  disabled?: boolean;
  hint?: string;
}) {
  return (
    <>
      <Field
        label="درصد افزایش هفتگی"
        inputMode="decimal"
        dir="ltr"
        value={weekly}
        onChange={(e) => setWeekly(normalizeDigits(e.target.value))}
        disabled={disabled}
        hint={hint}
      />
      <Field
        label="درصد افزایش ماهانه"
        inputMode="decimal"
        dir="ltr"
        value={monthly}
        onChange={(e) => setMonthly(normalizeDigits(e.target.value))}
        disabled={disabled}
        hint="افزایش ماهانه در تعداد ماه‌ها ضرب می‌شود؛ افزایش هفتگی یک‌باره است."
      />
    </>
  );
}
export function Products() {
  const can = useAccess();
  const [data, setData] = useState<ProductPage>();
  const [search, setSearch] = useState("");
  const [term, setTerm] = useState("");
  const [page, setPage] = useState(1);
  const [error, setError] = useState("");
  useEffect(() => {
    if (!can("products.view")) return;
    let active = true;
    setData(undefined);
    setError("");
    api
      .get<ProductPage>(
        `/catalog/products?administration=true&page=${page}&search=${encodeURIComponent(term)}`,
      )
      .then((d) => {
        if (active) setData(d);
      })
      .catch((e) => {
        if (active) setError(message(e));
      });
    return () => {
      active = false;
    };
  }, [page, term]);
  if (!can("products.view"))
    return <Notice>اجازه مشاهده این بخش را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title="محصولات فروشگاه"
        description="مشخصات، قیمت نقدی و وضعیت نمایش عمومی محصولات."
      >
        {can("products.create") && (
          <Link className="primary" to="/catalog/products/new">
            تعریف محصول
          </Link>
        )}
      </SectionTitle>
      <CatalogNavigation />
      <form
        className="card catalog-search"
        onSubmit={(e) => {
          e.preventDefault();
          setPage(1);
          setTerm(search.trim());
        }}
      >
        <SearchField
          source="staff-products"
          onChoose={(s) => {
            setSearch(s.label);
            setTerm(s.label);
            setPage(1);
          }}
          label="جستجوی محصول"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          maxLength={200}
        />
        <button className="primary">جستجو</button>
      </form>
      {error && <Notice>{error}</Notice>}
      {!data && !error && <Busy />}
      {data && (
        <>
          <section className="card">
            <div className="table-scroll">
              <table>
                <thead>
                  <tr>
                    <th>محصول</th>
                    <th>قیمت نقدی به ریال</th>
                    <th>دسته‌بندی</th>
                    <th>وضعیت</th>
                    <th>عملیات</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((p) => (
                    <tr key={p.id}>
                      <td>
                        <div className="catalog-product-name">
                          {p.images[0] && (
                            <img src={p.images[0].url} alt="عکس محصول" />
                          )}
                          <strong>{p.name}</strong>
                        </div>
                      </td>
                      <td>
                        <bdi>{rial(p.cashPrice)}</bdi>
                      </td>
                      <td>{p.categories.map((c) => c.name).join("، ")}</td>
                      <td>
                        <span
                          className={`tag ${p.administration.isPublished ? "green" : ""}`}
                        >
                          {p.administration.isPublished
                            ? "منتشرشده"
                            : "پیش‌نویس"}
                        </span>
                      </td>
                      <td>
                        {can("products.edit") && (
                          <Link
                            className="secondary"
                            to={`/catalog/products/${p.id}`}
                          >
                            ویرایش محصول
                          </Link>
                        )}{" "}
                        {p.administration.isPublished && (
                          <a
                            className="secondary"
                            href={`/products/${p.id}/${encodeURIComponent(p.slug)}`}
                            target="_blank"
                            rel="noopener noreferrer"
                          >
                            نمایش عمومی
                          </a>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {data.items.length === 0 && (
              <p className="empty">محصولی ثبت نشده است.</p>
            )}
          </section>
          <div className="pagination">
            <button
              className="secondary"
              disabled={page === 1}
              onClick={() => setPage((p) => p - 1)}
            >
              صفحه قبل
            </button>
            <span>صفحه {page.toLocaleString("fa-IR")}</span>
            <button
              className="secondary"
              disabled={page * data.pageSize >= data.totalCount}
              onClick={() => setPage((p) => p + 1)}
            >
              صفحه بعد
            </button>
          </div>
        </>
      )}
    </>
  );
}
export function ProductEditor() {
  const { productId } = useParams();
  const isNew = !productId;
  const can = useAccess();
  const navigate = useNavigate();
  const [categories, setCategories] = useState<Category[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [description, setDescription] = useState("");
  const [keywords, setKeywords] = useState("");
  const [cash, setCash] = useState("");
  const [weekly, setWeekly] = useState("");
  const [monthly, setMonthly] = useState("");
  const [published, setPublished] = useState(false);
  const [selected, setSelected] = useState<string[]>([]);
  const [images, setImages] = useState<Image[]>([]);
  const [videos, setVideos] = useState<string[]>([]);
  const [version, setVersion] = useState(emptyVersion);
  const allowed = can(isNew ? "products.create" : "products.edit");
  useEffect(() => {
    if (!allowed) return;
    let active = true;
    setLoaded(false);
    setError("");
    Promise.all([
      api.get<Category[]>("/catalog/categories"),
      isNew
        ? Promise.resolve(null)
        : api.get<Product>(
            `/catalog/products/${productId}?administration=true`,
          ),
    ])
      .then(([cats, p]) => {
        if (!active) return;
        setCategories(cats);
        if (p) {
          setName(p.name);
          setSlug(p.slug);
          setDescription(p.description);
          setKeywords(p.keywords);
          setCash(p.cashPrice);
          setWeekly(p.administration.weeklyPercentage ?? "");
          setMonthly(p.administration.monthlyPercentage ?? "");
          setPublished(p.administration.isPublished);
          setVersion(p.administration.version);
          setSelected(p.categories.map((c) => c.id));
          setImages(p.images);
          setVideos(p.videoUrls);
        }
        setLoaded(true);
      })
      .catch((e) => {
        if (active) setError(message(e));
      });
    return () => {
      active = false;
    };
  }, [productId, allowed]);
  async function save(e: FormEvent) {
    e.preventDefault();
    if (!selected.length) {
      setError("حداقل یک دسته‌بندی انتخاب کنید.");
      return;
    }
    setBusy(true);
    setError("");
    try {
      await api.send(
        `/catalog/products${isNew ? "" : `/${productId}`}`,
        {
          name,
          slug,
          description,
          keywords,
          cashPrice: cash,
          weeklyPercentage: weekly || null,
          monthlyPercentage: monthly || null,
          isPublished: published,
          categoryIds: selected,
          images: images.map((i) => ({
            imageId: i.imageId,
            alternativeText: i.alternativeText,
          })),
          videoUrls: videos.filter((v) => v.trim()).map((v) => v.trim()),
          version,
        },
        isNew ? "POST" : "PUT",
      );
      navigate("/catalog/products");
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  async function upload(file?: File) {
    if (!file) return;
    if (file.size > 10 * 1024 * 1024) {
      setError("حجم عکس باید حداکثر ۱۰ مگابایت باشد.");
      return;
    }
    setUploading(true);
    setError("");
    try {
      const image = await api.upload<{ imageId: string; url: string }>(
        "/catalog/images",
        file,
      );
      setImages((items) => [...items, { ...image, alternativeText: "" }]);
    } catch (e) {
      setError(message(e));
    } finally {
      setUploading(false);
    }
  }
  if (!allowed) return <Notice>اجازه ویرایش یا تعریف محصول را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title={isNew ? "تعریف محصول جدید" : "ویرایش محصول"}
        description="مبالغ به ریال ثبت می‌شوند؛ اولین عکس، تصویر اصلی محصول است."
      />
      <CatalogNavigation />
      {error && <Notice>{error}</Notice>}
      {!loaded && !error && <Busy />}
      {loaded && (
        <form
          className="card form-card catalog-editor"
          onSubmit={(e) => void save(e)}
        >
          <fieldset disabled={busy || uploading}>
            <div className="form-grid">
              <Field
                label="نام محصول"
                required
                maxLength={200}
                value={name}
                onChange={(e) => setName(e.target.value)}
              />
              <Field
                label="نشانی خوانای محصول"
                required
                maxLength={200}
                value={slug}
                onChange={(e) => setSlug(e.target.value)}
                hint="واژه‌های فارسی یا انگلیسی را با خط تیره جدا کنید؛ مانند عطر-طاهری."
              />
              <Field
                money
                label="قیمت نقدی به ریال"
                required
                inputMode="numeric"
                dir="ltr"
                value={cash}
                onChange={(e) => setCash(normalizeDigits(e.target.value))}
                disabled={!isNew && !can("pricing.manage")}
              />
              <Field
                label="برچسب‌های محصول"
                maxLength={1000}
                value={keywords}
                onChange={(e) => setKeywords(e.target.value)}
                hint="واژه‌های مرتبط برای جستجو و توضیح محصول؛ با ویرگول جدا کنید."
              />
              <RateFields
                weekly={weekly}
                monthly={monthly}
                setWeekly={setWeekly}
                setMonthly={setMonthly}
                disabled={!can("pricing.manage")}
              />
            </div>
            <label className="catalog-textarea">
              توضیحات محصول
              <textarea
                rows={7}
                maxLength={20000}
                value={description}
                onChange={(e) => setDescription(e.target.value)}
              />
            </label>
            <section className="inset-section">
              <h2>دسته‌بندی محصول</h2>
              {categories.length === 0 && (
                <Notice kind="info">ابتدا یک دسته‌بندی تعریف کنید.</Notice>
              )}
              <div className="catalog-category-options">
                {categories.map((c) => (
                  <label key={c.id}>
                    <input
                      type="checkbox"
                      checked={selected.includes(c.id)}
                      onChange={(e) =>
                        setSelected((ids) =>
                          e.target.checked
                            ? [...ids, c.id]
                            : ids.filter((id) => id !== c.id),
                        )
                      }
                    />
                    {categoryPath(c, categories)}
                  </label>
                ))}
              </div>
            </section>
            <section className="inset-section">
              <h2>عکس‌های محصول</h2>
              <p>
                فرمت‌های JPEG، PNG و WebP تا ۱۰ مگابایت؛ عکس‌ها به ترتیب ثبت
                نمایش داده می‌شوند.
              </p>
              <div className="catalog-images">
                {images.map((image, index) => (
                  <div key={image.imageId}>
                    <img
                      src={image.url}
                      alt={image.alternativeText || "عکس محصول"}
                    />
                    <Field
                      label={`متن جایگزین عکس ${(index + 1).toLocaleString("fa-IR")}`}
                      maxLength={300}
                      value={image.alternativeText}
                      onChange={(e) =>
                        setImages((all) =>
                          all.map((i) =>
                            i.imageId === image.imageId
                              ? { ...i, alternativeText: e.target.value }
                              : i,
                          ),
                        )
                      }
                    />
                    <div className="form-actions">
                      <button
                        className="secondary"
                        type="button"
                        disabled={index === 0}
                        onClick={() =>
                          setImages((all) => {
                            const next = [...all];
                            [next[index - 1], next[index]] = [
                              next[index],
                              next[index - 1],
                            ];
                            return next;
                          })
                        }
                      >
                        جلوتر
                      </button>
                      <button
                        className="secondary"
                        type="button"
                        onClick={() =>
                          setImages((all) =>
                            all.filter((i) => i.imageId !== image.imageId),
                          )
                        }
                      >
                        حذف از محصول
                      </button>
                    </div>
                  </div>
                ))}
              </div>
              {images.length < 20 && (
                <Field
                  label="افزودن عکس"
                  type="file"
                  accept="image/jpeg,image/png,image/webp"
                  onChange={(e) => {
                    void upload(e.target.files?.[0]);
                    e.target.value = "";
                  }}
                />
              )}
              {uploading && <Busy label="در حال آپلود عکس…" />}
            </section>
            <section className="inset-section">
              <h2>فیلم‌های محصول</h2>
              <p>لینک HTTPS فیلم یا صفحه نمایش آن را وارد کنید.</p>
              {videos.map((v, index) => (
                <div className="catalog-video-row" key={index}>
                  <Field
                    label={`لینک فیلم ${(index + 1).toLocaleString("fa-IR")}`}
                    type="url"
                    dir="ltr"
                    maxLength={2048}
                    value={v}
                    onChange={(e) =>
                      setVideos((all) =>
                        all.map((old, i) =>
                          i === index ? e.target.value : old,
                        ),
                      )
                    }
                  />
                  <button
                    className="secondary"
                    type="button"
                    onClick={() =>
                      setVideos((all) => all.filter((_, i) => i !== index))
                    }
                  >
                    حذف لینک
                  </button>
                </div>
              ))}
              {videos.length < 10 && (
                <button
                  className="secondary"
                  type="button"
                  onClick={() => setVideos((all) => [...all, ""])}
                >
                  افزودن لینک فیلم
                </button>
              )}
            </section>
            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={published}
                onChange={(e) => setPublished(e.target.checked)}
              />
              نمایش عمومی محصول
            </label>
            <div className="form-actions">
              <button className="primary">
                {busy ? "در حال ذخیره…" : "ذخیره محصول"}
              </button>
              <Link className="secondary" to="/catalog/products">
                بازگشت به محصولات
              </Link>
            </div>
          </fieldset>
        </form>
      )}
    </>
  );
}
function categoryPath(c: Category, all: Category[]) {
  const names = [c.name];
  const seen = new Set([c.id]);
  let parent = c.parentId;
  while (parent) {
    const p = all.find((item) => item.id === parent);
    if (!p || seen.has(p.id)) break;
    seen.add(p.id);
    names.unshift(p.name);
    parent = p.parentId;
  }
  return names.join(" / ");
}
export function Categories() {
  const can = useAccess();
  const [all, setAll] = useState<Category[]>([]);
  const [current, setCurrent] = useState<Category>();
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [parent, setParent] = useState("");
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [busy, setBusy] = useState(false);
  async function load() {
    setAll(await api.get<Category[]>("/catalog/categories"));
  }
  useEffect(() => {
    if (can("categories.manage")) load().catch((e) => setError(message(e)));
  }, []);
  function select(c?: Category) {
    setCurrent(c);
    setName(c?.name ?? "");
    setSlug(c?.slug ?? "");
    setParent(c?.parentId ?? "");
    setSuccess("");
  }
  async function save(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    setSuccess("");
    try {
      await api.send(
        `/catalog/categories${current ? `/${current.id}` : ""}`,
        {
          name,
          slug,
          parentId: parent || null,
          version: current?.version ?? emptyVersion,
        },
        current ? "PUT" : "POST",
      );
      await load();
      select();
      setSuccess("دسته‌بندی ذخیره شد.");
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  if (!can("categories.manage"))
    return <Notice>اجازه مدیریت دسته‌بندی‌ها را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title="دسته‌بندی محصولات"
        description="هر محصول می‌تواند به چند دسته یا زیردسته تعلق داشته باشد."
      />
      <CatalogNavigation />
      {error && <Notice>{error}</Notice>}
      {success && <Notice kind="success">{success}</Notice>}
      <div className="catalog-split">
        <section className="card">
          <h2>دسته‌های فروشگاه</h2>
          {all.map((c) => (
            <button
              key={c.id}
              className="catalog-category-button"
              onClick={() => select(c)}
            >
              {categoryPath(c, all)}
              <span>ویرایش</span>
            </button>
          ))}
          {all.length === 0 && <p>دسته‌ای ثبت نشده است.</p>}
        </section>
        <form className="card form-card" onSubmit={(e) => void save(e)}>
          <h2>{current ? "ویرایش دسته‌بندی" : "تعریف دسته‌بندی"}</h2>
          <fieldset disabled={busy}>
            <Field
              label="نام دسته"
              required
              maxLength={200}
              value={name}
              onChange={(e) => setName(e.target.value)}
            />
            <Field
              label="نشانی خوانای دسته"
              required
              maxLength={200}
              value={slug}
              onChange={(e) => setSlug(e.target.value)}
            />
            <label className="field">
              دسته والد
              <select
                value={parent}
                onChange={(e) => setParent(e.target.value)}
              >
                <option value="">بدون والد؛ دسته اصلی</option>
                {all
                  .filter((c) => c.id !== current?.id)
                  .map((c) => (
                    <option key={c.id} value={c.id}>
                      {categoryPath(c, all)}
                    </option>
                  ))}
              </select>
            </label>
            <div className="form-actions">
              <button className="primary">ذخیره دسته‌بندی</button>
              <button
                className="secondary"
                type="button"
                onClick={() => select()}
              >
                تعریف دسته جدید
              </button>
            </div>
          </fieldset>
        </form>
      </div>
    </>
  );
}
export function CatalogPricing() {
  const can = useAccess();
  const { user } = useSession();
  const [params] = useSearchParams();
  const [settings, setSettings] = useState<Pricing>();
  const [weekly, setWeekly] = useState("");
  const [monthly, setMonthly] = useState("");
  const [weeks, setWeeks] = useState("4");
  const [months, setMonths] = useState("4");
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [busy, setBusy] = useState(false);
  const [customerId, setCustomerId] = useState(params.get("customerId") ?? "");
  const [customerSearch, setCustomerSearch] = useState("");
  const [customers, setCustomers] = useState<
    { id: string; firstName: string; lastName: string; mobileNumber: string }[]
  >([]);
  const [overrides, setOverrides] = useState<Override[]>();
  const [productId, setProductId] = useState("");
  const [productSearch, setProductSearch] = useState("");
  const [products, setProducts] = useState<Product[]>([]);
  const [customWeekly, setCustomWeekly] = useState("");
  const [customMonthly, setCustomMonthly] = useState("");
  useEffect(() => {
    if (!can("pricing.manage")) return;
    api
      .get<Pricing>("/catalog/pricing")
      .then((s) => {
        setSettings(s);
        setWeekly(s.weeklyPercentage ?? "");
        setMonthly(s.monthlyPercentage ?? "");
        setWeeks(String(s.maximumWeeks));
        setMonths(String(s.maximumMonths));
      })
      .catch((e) => setError(message(e)));
  }, []);
  useEffect(() => {
    if (!can("pricing.manage")) return;
    let active = true;
    const timer = setTimeout(() => {
      api
        .get<ProductPage>(
          `/catalog/products?administration=true&search=${encodeURIComponent(productSearch)}`,
        )
        .then((p) => {
          if (active) setProducts(p.items);
        })
        .catch((e) => {
          if (active) setError(message(e));
        });
    }, 250);
    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [productSearch]);
  useEffect(() => {
    setOverrides(undefined);
    setProductId("");
    setCustomWeekly("");
    setCustomMonthly("");
    if (!customerId) return;
    let active = true;
    api
      .get<Override[]>(`/catalog/customer-pricing/${customerId}`)
      .then((rows) => {
        if (active) setOverrides(rows);
      })
      .catch((e) => {
        if (active) setError(message(e));
      });
    return () => {
      active = false;
    };
  }, [customerId]);
  useEffect(() => {
    const existing = overrides?.find((r) => (r.productId ?? "") === productId);
    setCustomWeekly(existing?.weeklyPercentage ?? "");
    setCustomMonthly(existing?.monthlyPercentage ?? "");
  }, [overrides, productId]);
  async function saveSettings(e: FormEvent) {
    e.preventDefault();
    if (!settings) return;
    setBusy(true);
    setError("");
    setSuccess("");
    try {
      const result = await api.send<{ version: string }>(
        "/catalog/pricing",
        {
          weeklyPercentage: weekly || null,
          monthlyPercentage: monthly || null,
          maximumWeeks: Number(weeks),
          maximumMonths: Number(months),
          version: settings.version,
        },
        "PUT",
      );
      setSettings({ ...settings, version: result.version });
      setSuccess("تنظیمات عمومی قیمت‌گذاری ذخیره شد.");
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  async function findCustomers(e: FormEvent) {
    e.preventDefault();
    setError("");
    try {
      setCustomers(
        await api.get(
          `/catalog/pricing-customers?search=${encodeURIComponent(customerSearch)}`,
        ),
      );
    } catch (e) {
      setError(message(e));
    }
  }
  async function saveOverride(e: FormEvent) {
    e.preventDefault();
    if (!customerId || !overrides) return;
    setBusy(true);
    setError("");
    setSuccess("");
    const existing = overrides.find((r) => (r.productId ?? "") === productId);
    try {
      await api.send(
        `/catalog/customer-pricing/${customerId}`,
        {
          productId: productId || null,
          weeklyPercentage: customWeekly || null,
          monthlyPercentage: customMonthly || null,
          version: existing?.version ?? emptyVersion,
        },
        "PUT",
      );
      setOverrides(await api.get(`/catalog/customer-pricing/${customerId}`));
      setSuccess("درصد اختصاصی مشتری ذخیره شد.");
    } catch (e) {
      setError(message(e));
    } finally {
      setBusy(false);
    }
  }
  if (!can("pricing.manage"))
    return <Notice>اجازه مدیریت قیمت‌گذاری را ندارید.</Notice>;
  return (
    <>
      <SectionTitle
        title="قیمت‌گذاری اقساط"
        description="اولویت درصدها: مشتری و محصول، مشتری، محصول و سپس تنظیم عمومی. نرخ هفتگی و ماهانه مستقل‌اند."
      />
      <CatalogNavigation />
      {error && <Notice>{error}</Notice>}
      {success && <Notice kind="success">{success}</Notice>}
      <form className="card form-card" onSubmit={(e) => void saveSettings(e)}>
        <h2>تنظیم عمومی فروشگاه</h2>
        {!settings ? (
          <Busy />
        ) : (
          <fieldset disabled={busy}>
            <div className="form-grid">
              <RateFields
                weekly={weekly}
                monthly={monthly}
                setWeekly={setWeekly}
                setMonthly={setMonthly}
                hint="مقدار خالی یعنی قیمت اقساط بدون تعیین درصد در سطوح اختصاصی در دسترس نیست."
              />
              <Field
                label="حداکثر اقساط هفتگی"
                type="number"
                min={1}
                max={2147483647}
                step={1}
                required
                value={weeks}
                onChange={(e) => setWeeks(e.target.value)}
                disabled={!user!.roles.includes("SuperAdmin")}
              />
              <Field
                label="حداکثر اقساط ماهانه"
                type="number"
                min={1}
                max={2147483647}
                step={1}
                required
                value={months}
                onChange={(e) => setMonths(e.target.value)}
                disabled={!user!.roles.includes("SuperAdmin")}
              />
            </div>
            <p className="ledger-note">
              حداقل انتخاب یک قسط است. تغییر سقف تعداد اقساط فقط در اختیار مدیر
              کل است. مبلغ نهایی به نزدیک‌ترین ریال و نیم‌ریال رو به بالا گرد
              می‌شود.
            </p>
            <button className="primary">ذخیره تنظیمات عمومی</button>
          </fieldset>
        )}
      </form>
      <section className="card form-card">
        <h2>درصد اختصاصی مشتری</h2>
        <form
          className="catalog-search"
          onSubmit={(e) => void findCustomers(e)}
        >
          <SearchField
            source="pricing-customers"
            onChoose={(s) => {
              setCustomerSearch(s.label);
              setCustomerId(s.id);
            }}
            label="جستجوی نام یا همراه مشتری"
            value={customerSearch}
            onChange={(e) => setCustomerSearch(e.target.value)}
            maxLength={200}
          />
          <button className="secondary">جستجوی مشتری</button>
        </form>
        <label className="field">
          انتخاب مشتری
          <select
            value={customerId}
            onChange={(e) => setCustomerId(e.target.value)}
          >
            <option value="">ابتدا مشتری را انتخاب کنید</option>
            {customerId && !customers.some((c) => c.id === customerId) && (
              <option value={customerId}>مشتری شماره {customerId}</option>
            )}
            {customers.map((c) => (
              <option key={c.id} value={c.id}>
                مشتری {c.firstName} {c.lastName} ـ {c.mobileNumber}
              </option>
            ))}
          </select>
        </label>
        {customerId && !overrides && <Busy />}
        {customerId && overrides && (
          <form onSubmit={(e) => void saveOverride(e)}>
            <fieldset disabled={busy}>
              <SearchField
                source="pricing-products"
                onChoose={(s) => {
                  setProductSearch(s.label);
                  setProductId(s.id);
                }}
                label="جستجوی محصول برای درصد اختصاصی"
                value={productSearch}
                onChange={(e) => setProductSearch(e.target.value)}
                maxLength={200}
              />
              <label className="field">
                دامنه درصد اختصاصی
                <select
                  value={productId}
                  onChange={(e) => setProductId(e.target.value)}
                >
                  <option value="">همه محصولات این مشتری</option>
                  {productId && !products.some((p) => p.id === productId) && (
                    <option value={productId}>محصول شماره {productId}</option>
                  )}
                  {products.map((p) => (
                    <option value={p.id} key={p.id}>
                      محصول {p.name}
                    </option>
                  ))}
                </select>
              </label>
              <div className="form-grid">
                <RateFields
                  weekly={customWeekly}
                  monthly={customMonthly}
                  setWeekly={setCustomWeekly}
                  setMonthly={setCustomMonthly}
                />
              </div>
              <button className="primary">ذخیره درصد اختصاصی</button>
            </fieldset>
            <div className="catalog-override-list">
              <h3>درصدهای ثبت‌شده مشتری</h3>
              {overrides.map((r) => (
                <button
                  className="catalog-category-button"
                  type="button"
                  key={r.productId ?? "all"}
                  onClick={() => setProductId(r.productId ?? "")}
                >
                  دامنه{" "}
                  {r.productId ? `محصول شماره ${r.productId}` : "همه محصولات"}
                  <span>
                    هفتگی {r.weeklyPercentage ?? "ارث‌بری"}؛ ماهانه{" "}
                    {r.monthlyPercentage ?? "ارث‌بری"}
                  </span>
                </button>
              ))}
            </div>
          </form>
        )}
      </section>
    </>
  );
}
