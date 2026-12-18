namespace TaheriShop.Application.Contract.Identity;

public static class UserPermissions
{
    public const string CreateInvoices = "invoices.create";
    public const string RecordPayments = "payments.record";
    public const string CreateProducts = "products.create";
    public const string ViewProducts = "products.view";
    public const string ViewCustomerAccounts = "customer-accounts.view";
    public const string ManageCustomers = "customers.manage";
    public const string ManageReturns = "returns.manage";
    public const string ManageInstallments = "installments.manage";
    public const string CorrectTransactions = "transactions.correct";

    public static IReadOnlyCollection<string> All { get; } = Array.AsReadOnly(new[]
    {
        CreateInvoices, RecordPayments, CreateProducts, ViewProducts, ViewCustomerAccounts,
        ManageCustomers, ManageReturns, ManageInstallments, CorrectTransactions
    });

    public static IReadOnlyCollection<string> OperatorDefaults { get; } = Array.AsReadOnly(new[]
    {
        CreateInvoices, RecordPayments, CreateProducts, ViewProducts, ViewCustomerAccounts
    });
}
