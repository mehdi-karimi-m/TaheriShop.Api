using TaheriShop.Application.Contract.Identity;
using TaheriShop.Application.Identity;

namespace TaheriShop.Application.UnitTests;

public class PermissionEvaluatorTests
{
    [Fact]
    public void Operator_DefaultPermissionsMatchAgreedScope()
    {
        var defaults = new[]
        {
            UserPermissions.CreateInvoices, UserPermissions.RecordPayments, UserPermissions.CreateProducts,
            UserPermissions.ViewProducts, UserPermissions.EditProducts, UserPermissions.ManageCategories,
            UserPermissions.ManagePricing, UserPermissions.ViewCustomerAccounts, UserPermissions.ReviewCardReceipts
        };

        foreach (var permission in UserPermissions.All)
        {
            Assert.Equal(defaults.Contains(permission),
                PermissionEvaluator.IsGranted(permission, [UserRoles.Operator], new Dictionary<string, bool>()));
        }
    }

    [Fact]
    public void SuperAdmin_HasAllRegisteredPermissionsEvenWhenOverrideDenies()
    {
        foreach (var permission in UserPermissions.All)
        {
            Assert.True(PermissionEvaluator.IsGranted(permission, [UserRoles.SuperAdmin],
                new Dictionary<string, bool> { [permission] = false }));
        }
    }

    [Fact]
    public void Operator_ExplicitGrantAndDenialOverrideRoleDefaults()
    {
        var overrides = new Dictionary<string, bool>
        {
            [UserPermissions.ManageCustomers] = true,
            [UserPermissions.RecordPayments] = false,
            [UserPermissions.ReviewCardReceipts] = false
        };

        Assert.True(PermissionEvaluator.IsGranted(UserPermissions.ManageCustomers, [UserRoles.Operator], overrides));
        Assert.False(PermissionEvaluator.IsGranted(UserPermissions.RecordPayments, [UserRoles.Operator], overrides));
        Assert.False(PermissionEvaluator.IsGranted(UserPermissions.ReviewCardReceipts, [UserRoles.Operator], overrides));
    }

    [Theory]
    [InlineData(UserRoles.Customer)]
    [InlineData("UnknownRole")]
    public void NonStaffRole_CannotAccessAdministrativePermission(string role)
    {
        Assert.False(PermissionEvaluator.IsGranted(UserPermissions.ManageCustomers, [role],
            new Dictionary<string, bool> { [UserPermissions.ManageCustomers] = true }));
    }

    [Fact]
    public void UnknownPermission_IsNeverGranted()
    {
        Assert.False(PermissionEvaluator.IsGranted("unknown", [UserRoles.SuperAdmin], new Dictionary<string, bool>()));
    }
}
