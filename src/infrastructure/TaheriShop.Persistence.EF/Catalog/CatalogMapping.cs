using Microsoft.EntityFrameworkCore;
using TaheriShop.Domain.Catalog;
using TaheriShop.Persistence.EF.Customers;

namespace TaheriShop.Persistence.EF.Catalog;

public static class CatalogMapping
{
    public static void Configure(ModelBuilder builder)
    {
        var product = builder.Entity<Product>();
        product.ToTable("Products"); product.Ignore(p => p.DomainEvents);
        product.Property(p => p.Name).HasMaxLength(200);
        product.Property(p => p.Slug).HasMaxLength(200);
        product.HasIndex(p => p.Slug).IsUnique();
        product.Property(p => p.Description).HasMaxLength(20000);
        product.Property(p => p.Keywords).HasMaxLength(1000);
        product.Property(p => p.CashPrice).HasPrecision(28, 8);
        product.Property(p => p.WeeklyPercentage).HasPrecision(28, 8);
        product.Property(p => p.MonthlyPercentage).HasPrecision(28, 8);
        product.Property(p => p.Version).IsConcurrencyToken();
        var category = builder.Entity<ProductCategory>();
        category.Property(c => c.Name).HasMaxLength(200);
        category.Property(c => c.Slug).HasMaxLength(200);
        category.HasIndex(c => c.Slug).IsUnique();
        category.Property(c => c.Version).IsConcurrencyToken();
        category.HasOne<ProductCategory>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
        var link = builder.Entity<ProductCategoryLink>();
        link.HasKey(l => new { l.ProductId, l.CategoryId });
        link.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ProductCategory>().WithMany().HasForeignKey(l => l.CategoryId).OnDelete(DeleteBehavior.Restrict);
        var image = builder.Entity<ProductImage>();
        image.HasKey(i => new { i.ProductId, i.ImageId });
        image.Property(i => i.AlternativeText).HasMaxLength(300);
        image.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
        image.HasOne<CatalogImage>().WithMany().HasForeignKey(i => i.ImageId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CatalogImage>().Property(i => i.ContentType).HasMaxLength(32);
        var video = builder.Entity<ProductVideo>();
        video.HasKey(v => new { v.ProductId, v.Position });
        video.Property(v => v.Url).HasMaxLength(2048);
        video.HasOne<Product>().WithMany().HasForeignKey(v => v.ProductId).OnDelete(DeleteBehavior.Restrict);
        var settings = builder.Entity<CatalogPricingSettings>();
        settings.Property(s => s.Version).IsConcurrencyToken();
        settings.Property(s => s.WeeklyPercentage).HasPrecision(28, 8);
        settings.Property(s => s.MonthlyPercentage).HasPrecision(28, 8);
        settings.HasData(new CatalogPricingSettings { Id = 1, Version = new Guid("a98a39ee-ef57-4654-844b-af1a3e4cbe51") });
        var customer = builder.Entity<CustomerPriceOverride>();
        customer.Property(c => c.Version).IsConcurrencyToken();
        customer.Property(c => c.WeeklyPercentage).HasPrecision(28, 8);
        customer.Property(c => c.MonthlyPercentage).HasPrecision(28, 8);
        customer.HasIndex(c => new { c.CustomerId, c.ProductId }).IsUnique().HasFilter("[ProductId] IS NOT NULL");
        customer.HasIndex(c => c.CustomerId).IsUnique().HasFilter("[ProductId] IS NULL");
        customer.HasOne<CustomerRecord>().WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
        customer.HasOne<Product>().WithMany().HasForeignKey(c => c.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
