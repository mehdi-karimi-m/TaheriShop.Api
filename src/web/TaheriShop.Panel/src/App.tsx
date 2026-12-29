import { CardTransferPanel, ReceivingCards } from "./pages/CardTransfers";
import { OnlinePayments } from "./pages/OnlinePayments";
import { useEffect, useRef, useState } from "react";
import {
  BrowserRouter,
  Link,
  Navigate,
  NavLink,
  Outlet,
  Route,
  Routes,
  useLocation,
} from "react-router-dom";
import {
  ClipboardList,
  Package,
  Home,
  LogOut,
  Menu,
  Settings,
  ShieldCheck,
  Users as UsersIcon,
  X,
} from "lucide-react";
import { api, message } from "./api";
import { SessionProvider, useSession } from "./session";
import {
  Brand,
  Busy,
  Notice,
  permissionLabels,
  roleLabel,
  SectionTitle,
} from "./ui";
import { Login } from "./pages/Login";
import { Security } from "./pages/Security";
import { SecurityAdmin, SecurityAudit, Users } from "./pages/Admin";
import {
  Customers,
  NewCustomer,
  CustomerDetail,
  MyStatement,
} from "./pages/Customers";
import {
  Products,
  ProductEditor,
  Categories,
  CatalogPricing,
} from "./pages/Catalog";
import {
  FinancialDesk,
  NewInvoice,
  NewPayment,
  NewAdjustment,
  Documents,
  DocumentDetail,
} from "./pages/Finance";
import { NewReturn, Installments } from "./pages/ReturnsInstallments";
function Protected({ admin = false }: { admin?: boolean }) {
  const { user } = useSession();
  if (!user) return <Navigate to="/login" replace />;
  if (admin && !user.roles.includes("SuperAdmin"))
    return (
      <>
        <SectionTitle
          title="دسترسی محدود است"
          description="این بخش فقط برای مدیر کل سایت در دسترس است."
        />
        <Link className="secondary" to="/account">
          بازگشت به حساب
        </Link>
      </>
    );
  return <Outlet />;
}
function Layout() {
  const { user, refresh } = useSession();
  const [menu, setMenu] = useState(false);
  const [mobile, setMobile] = useState(
    () => window.matchMedia("(max-width: 800px)").matches,
  );
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const location = useLocation();
  const content = useRef<HTMLDivElement>(null);
  const sidebar = useRef<HTMLElement>(null);
  const menuButton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    const media = window.matchMedia("(max-width: 800px)");
    const update = () => {
      setMobile(media.matches);
      setMenu(false);
    };
    media.addEventListener("change", update);
    return () => media.removeEventListener("change", update);
  }, []);
  useEffect(() => {
    if (!menu || !mobile) return;
    sidebar.current?.querySelector<HTMLButtonElement>("button")?.focus();
    function keyboard(event: KeyboardEvent) {
      if (event.key === "Escape") {
        setMenu(false);
        menuButton.current?.focus();
      } else if (event.key === "Tab") {
        const items =
          sidebar.current?.querySelectorAll<HTMLElement>("a, button");
        if (!items?.length) return;
        const first = items[0],
          last = items[items.length - 1];
        if (event.shiftKey && document.activeElement === first) {
          event.preventDefault();
          last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
          event.preventDefault();
          first.focus();
        }
      }
    }
    document.addEventListener("keydown", keyboard);
    return () => document.removeEventListener("keydown", keyboard);
  }, [menu, mobile]);
  useEffect(() => {
    setMenu(false);
    content.current?.focus();
    window.scrollTo(0, 0);
  }, [location.pathname]);
  async function logout() {
    setBusy(true);
    setError("");
    try {
      await api.send("/auth/logout");
      await refresh();
    } catch (error) {
      setError(message(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className="app-shell">
      <a className="skip-link" href="#content">
        رفتن به محتوای اصلی
      </a>
      <aside
        ref={sidebar}
        id="panel-menu"
        inert={mobile && !menu}
        className={`sidebar ${menu ? "open" : ""}`}
        aria-label="منوی پنل"
      >
        <div className="sidebar-brand">
          <Brand />
          <button
            className="icon-button mobile-only"
            aria-label="بستن منو"
            onClick={() => setMenu(false)}
          >
            <X />
          </button>
        </div>
        <p className="nav-caption">فضای کار شما</p>
        {user!.permissions.includes("payments.record") && (
          <NavLink to="/finance/online-payments">پرداخت‌های آنلاین</NavLink>
        )}
        {user!.roles.includes("SuperAdmin") && (
          <NavLink to="/admin/receiving-cards">کارت‌های مقصد واریز</NavLink>
        )}
        {user!.permissions.includes("card-receipts.review") && (
          <NavLink to="/finance/card-receipts">
            بررسی رسیدهای کارت‌به‌کارت
          </NavLink>
        )}
        {user!.roles.includes("Customer") && (
          <>
            <NavLink to="/my/installments">اقساط من</NavLink>
            <NavLink to="/my/online-payments">پرداخت و اعلام رسید</NavLink>
          </>
        )}
        <nav>
          <NavLink to="/account">
            <Home size={20} />
            حساب من
          </NavLink>
          {(user!.permissions.includes("customer-accounts.view") ||
            user!.permissions.includes("customers.manage")) && (
            <NavLink to="/customers">
              <UsersIcon size={20} />
              مشتریان و حساب‌ها
            </NavLink>
          )}
          {user!.roles.includes("Customer") && (
            <NavLink to="/my/statement">
              <ClipboardList size={20} />
              وضعیت حساب من
            </NavLink>
          )}
          {(user!.permissions.includes("products.view") ||
            user!.permissions.includes("products.create") ||
            user!.permissions.includes("categories.manage") ||
            user!.permissions.includes("pricing.manage")) && (
            <NavLink
              to={
                user!.permissions.includes("products.view")
                  ? "/catalog/products"
                  : user!.permissions.includes("products.create")
                    ? "/catalog/products/new"
                    : user!.permissions.includes("categories.manage")
                      ? "/catalog/categories"
                      : "/catalog/pricing"
              }
            >
              <Package size={20} />
              محصولات و قیمت‌گذاری
            </NavLink>
          )}
          {(user!.permissions.includes("invoices.create") ||
            user!.permissions.includes("payments.record") ||
            user!.permissions.includes("transactions.correct") ||
            user!.permissions.includes("customer-accounts.view")) && (
            <NavLink to="/finance">
              <ClipboardList size={20} />
              فاکتورها و ثبت‌های مالی
            </NavLink>
          )}
          {user!.roles.includes("Customer") && (
            <NavLink to="/my/documents">
              <ClipboardList size={20} />
              فاکتورها و اسناد من
            </NavLink>
          )}
          <a href="/products">مشاهده فروشگاه</a>
          <NavLink to="/security">
            <ShieldCheck size={20} />
            امنیت حساب
          </NavLink>
          {user!.roles.includes("SuperAdmin") && (
            <>
              <p className="nav-caption">مدیریت فروشگاه</p>
              <NavLink to="/admin/users">
                <UsersIcon size={20} />
                مدیریت کاربران
              </NavLink>
              <NavLink to="/admin/security">
                <Settings size={20} />
                تنظیمات امنیتی
              </NavLink>
              <NavLink to="/admin/audit">
                <ClipboardList size={20} />
                سوابق امنیتی
              </NavLink>
            </>
          )}
        </nav>
        <div className="sidebar-foot">
          <span className="mini-mark">ط</span>
          <strong>عطرِ یک آشنایی قدیمی</strong>
          <p>فروشگاه عطر و ادکلن طاهری</p>
        </div>
      </aside>
      {menu && (
        <button
          className="menu-backdrop"
          aria-label="بستن منو"
          onClick={() => setMenu(false)}
        />
      )}
      <div className="workspace" inert={mobile && menu}>
        <header className="topbar">
          <div className="topbar-title">
            <button
              className="icon-button mobile-only"
              aria-label="باز کردن منو"
              ref={menuButton}
              aria-controls="panel-menu"
              aria-expanded={menu}
              onClick={() => setMenu(true)}
            >
              <Menu />
            </button>
            <span>
              پنل{" "}
              {user!.roles.includes("SuperAdmin") ||
              user!.roles.includes("Operator")
                ? "مدیریت"
                : "مشتریان"}
            </span>
            <span className="topbar-separator" />
            <span className="muted">فروشگاه طاهری</span>
          </div>
          <div className="topbar-account">
            <span className="avatar">{user!.firstName.slice(0, 1)}</span>
            <div>
              <strong>
                {user!.firstName} {user!.lastName}
              </strong>
              <small>{user!.roles.map(roleLabel).join("، ")}</small>
            </div>
            <button
              className="icon-button"
              aria-label="خروج از حساب"
              onClick={() => void logout()}
              disabled={busy}
            >
              <LogOut size={20} />
            </button>
          </div>
        </header>
        <main className="page-content" id="content" ref={content} tabIndex={-1}>
          {error && <Notice>{error}</Notice>}
          <Outlet />
        </main>
        <footer className="workspace-footer">
          فروشگاه عطر و ادکلن طاهری<span>همراه خوش‌حساب شما</span>
        </footer>
      </div>
    </div>
  );
}
function Account() {
  const { user } = useSession();
  return (
    <>
      <SectionTitle
        title={`سلام ${user!.firstName}، خوش آمدید`}
        description="مشخصات و تنظیمات حساب کاربری شما در یک نگاه."
      />
      <div className="account-grid">
        <section className="card profile-card">
          <div className="profile-top">
            <span className="avatar large">{user!.firstName.slice(0, 1)}</span>
            <div>
              <h2>
                {user!.firstName} {user!.lastName}
              </h2>
              <p>{user!.roles.map(roleLabel).join("، ")}</p>
            </div>
            <span className="tag green">حساب فعال</span>
          </div>
          <dl className="details-grid">
            <div>
              <dt>نام کاربری</dt>
              <dd>
                <bdi>{user!.userName}</bdi>
              </dd>
            </div>
            <div>
              <dt>شماره همراه</dt>
              <dd>
                <bdi>{user!.mobileNumber}</bdi>
              </dd>
            </div>
            <div>
              <dt>تلفن ثابت</dt>
              <dd>
                <bdi>{user!.landlineNumber || "ثبت نشده"}</bdi>
              </dd>
            </div>
            <div>
              <dt>نشانی ایمیل</dt>
              <dd>
                <bdi>{user!.email || "ثبت نشده"}</bdi>
              </dd>
            </div>
            <div className="full">
              <dt>آدرس</dt>
              <dd>{user!.address || "ثبت نشده"}</dd>
            </div>
          </dl>
          <p className="profile-note">
            برای اصلاح مشخصات، با مدیر فروشگاه تماس بگیرید.
          </p>
        </section>
        <section className="card protection-card">
          <span className="feature-icon">
            <ShieldCheck size={30} />
          </span>
          <h2>آرامش خاطر، یک قدم نزدیک‌تر</h2>
          <p>
            {user!.twoFactorEnabled
              ? "ورود دومرحله‌ای حساب شما فعال است. می‌توانید تنظیمات آن را بررسی کنید."
              : "با فعال کردن ورود دومرحله‌ای، از حساب خود با پیامک یا برنامه احراز هویت محافظت کنید."}
          </p>
          <Link className="primary" to="/security">
            مدیریت امنیت حساب
          </Link>
          <span className={`tag ${user!.twoFactorEnabled ? "green" : ""}`}>
            {user!.twoFactorEnabled
              ? "ورود دومرحله‌ای فعال"
              : "ورود با نام کاربری و رمز عبور"}
          </span>
        </section>
      </div>
      {user!.permissions.length > 0 && (
        <section className="card permissions-summary">
          <h2>دسترسی‌های حساب شما</h2>
          <p className="muted">مجوزهای فعلی شما برای فعالیت در فروشگاه</p>
          <div className="permission-chips">
            {user!.permissions.map((permission) => (
              <span key={permission}>
                <ShieldCheck size={16} />
                {permissionLabels[permission] ?? "دسترسی دیگر"}
              </span>
            ))}
          </div>
        </section>
      )}
    </>
  );
}
function ApplicationRoutes() {
  const formLocation = useLocation();
  const { loading, error, refresh } = useSession();
  if (loading)
    return (
      <div className="startup">
        <Brand />
        <Busy />
      </div>
    );
  if (error)
    return (
      <div className="startup">
        <Brand />
        <Notice>{error}</Notice>
        <button className="primary" onClick={() => void refresh()}>
          تلاش دوباره
        </button>
      </div>
    );
  return (
    <Routes>
      <Route path="/login" element={<Login />} />
      <Route element={<Protected />}>
        <Route element={<Layout />}>
          <Route path="/account" element={<Account />} />
          <Route path="/security" element={<Security />} />
          <Route path="/finance" element={<FinancialDesk />} />
          <Route
            path="/finance/returns/new"
            element={<NewReturn key={formLocation.key} />}
          />
          <Route
            path="/finance/installments"
            element={<Installments key={formLocation.key} />}
          />
          <Route path="/my/installments" element={<Installments own />} />
          <Route
            path="/finance/card-receipts"
            element={<CardTransferPanel own={false} />}
          />
          <Route path="/my/online-payments" element={<OnlinePayments />} />
          <Route
            path="/my/online-payments/:paymentId"
            element={<OnlinePayments />}
          />
          <Route
            path="/finance/online-payments"
            element={<OnlinePayments own={false} />}
          />
          <Route
            path="/finance/invoices/new"
            element={<NewInvoice key={formLocation.key} />}
          />
          <Route
            path="/finance/payments/new"
            element={<NewPayment key={formLocation.key} />}
          />
          <Route
            path="/finance/adjustments/new"
            element={<NewAdjustment key={formLocation.key} />}
          />
          <Route
            path="/finance/customers/:customerId"
            element={<Documents />}
          />
          <Route
            path="/finance/documents/:documentId"
            element={<DocumentDetail key={formLocation.key} />}
          />
          <Route path="/my/documents" element={<Documents own />} />
          <Route
            path="/my/documents/:documentId"
            element={<DocumentDetail key={formLocation.key} own />}
          />
          <Route path="/catalog/products" element={<Products />} />
          <Route path="/catalog/products/new" element={<ProductEditor />} />
          <Route
            path="/catalog/products/:productId"
            element={<ProductEditor />}
          />
          <Route path="/catalog/categories" element={<Categories />} />
          <Route path="/catalog/pricing" element={<CatalogPricing />} />
          <Route path="/customers" element={<Customers />} />
          <Route path="/customers/new" element={<NewCustomer />} />
          <Route path="/customers/:customerId" element={<CustomerDetail />} />
          <Route path="/my/statement" element={<MyStatement />} />
          <Route element={<Protected admin />}>
            <Route path="/admin/receiving-cards" element={<ReceivingCards />} />
            <Route path="/admin/users" element={<Users />} />
            <Route path="/admin/security" element={<SecurityAdmin />} />
            <Route path="/admin/audit" element={<SecurityAudit />} />
          </Route>
          <Route path="*" element={<Navigate to="/account" replace />} />
        </Route>
      </Route>
      <Route path="*" element={<Navigate to="/account" replace />} />
    </Routes>
  );
}
export function App() {
  return (
    <BrowserRouter basename="/panel">
      <SessionProvider>
        <ApplicationRoutes />
      </SessionProvider>
    </BrowserRouter>
  );
}
