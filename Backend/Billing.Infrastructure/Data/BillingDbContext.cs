using Billing.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Billing.Application.Interfaces;
using System.Text.Json;

namespace Billing.Infrastructure.Data;

public class BillingDbContext : DbContext
{
    private readonly ICurrentUserService? _currentUserService;
    public BillingDbContext(DbContextOptions<BillingDbContext> options, ICurrentUserService? currentUserService = null)
        : base(options)
    {
        _currentUserService = currentUserService;
    }

    public DbSet<Tenant> Tenants { get; set; }

    public DbSet<User> Users { get; set; }

    public DbSet<UserSession> UserSessions { get; set; }

    public DbSet<Role> Roles { get; set; }

    public DbSet<Permission> Permissions { get; set; }

    public DbSet<RolePermission> RolePermissions { get; set; }

    public DbSet<Customer> Customers { get; set; }

    public DbSet<CustomerAddress> CustomerAddresses { get; set; }

    public DbSet<AuditLog> AuditLogs { get; set; }

    public DbSet<ProductCategory> ProductCategories { get; set; }

    public DbSet<Product> Products { get; set; }

    public DbSet<ServicePricingPlan> ServicePricingPlans { get; set; }

    public DbSet<DiscountRule> DiscountRules { get; set; }

    public DbSet<TaxRate> TaxRates { get; set; }

    public DbSet<TaxSetting> TaxSettings { get; set; }

    public DbSet<ChargeConfiguration> ChargeConfigurations { get; set; }

    public DbSet<NumberingSetting> NumberingSettings { get; set; }

    public DbSet<DiscountSetting> DiscountSettings { get; set; }

    public DbSet<Quotation> Quotations { get; set; }

    public DbSet<QuotationItem> QuotationItems { get; set; }

    public DbSet<QuotationCommunication> QuotationCommunications { get; set; }

    public DbSet<Invoice> Invoices { get; set; }
    public DbSet<InvoiceCommunication> InvoiceCommunications { get; set; }

    public DbSet<InvoiceItem> InvoiceItems { get; set; }

    public DbSet<InvoiceTemplate> InvoiceTemplates { get; set; }

    public DbSet<SoftwareSubscription> SoftwareSubscriptions { get; set; }
    public DbSet<SubscriptionHistory> SubscriptionHistories { get; set; }
    public DbSet<SubscriptionReminderSetting> SubscriptionReminderSettings { get; set; }
    public DbSet<SubscriptionTriggerEvent> SubscriptionTriggerEvents { get; set; }

    public DbSet<TemplateVersion> TemplateVersions { get; set; }

    public DbSet<InvoiceSnapshot> InvoiceSnapshots { get; set; }

    public DbSet<GeneratedDocument> GeneratedDocuments { get; set; }

    public DbSet<Payment> Payments { get; set; }

    public DbSet<InvoicePaymentAllocation> InvoicePaymentAllocations { get; set; }

    public DbSet<CreditNote> CreditNotes { get; set; }

    public DbSet<CreditNoteItem> CreditNoteItems { get; set; }

    public DbSet<CreditNoteRefund> CreditNoteRefunds { get; set; }

    public DbSet<NotificationTemplate> NotificationTemplates { get; set; }
    public DbSet<NotificationLog> NotificationLogs { get; set; }
    public DbSet<InAppNotification> InAppNotifications { get; set; }

    public DbSet<IntegrationApplication> IntegrationApplications { get; set; }
    public DbSet<Webhook> Webhooks { get; set; }
    public DbSet<WebhookDelivery> WebhookDeliveries { get; set; }
    public DbSet<OutboxMessage> OutboxMessages { get; set; }
    public DbSet<ExportJob> ExportJobs { get; set; }
    public DbSet<CountrySetting> CountrySettings { get; set; }
    public DbSet<ReminderSetting> ReminderSettings { get; set; }
    public DbSet<PlatformSetting> PlatformSettings { get; set; }
    public DbSet<PaymentGatewaySetting> PaymentGatewaySettings { get; set; }
    public DbSet<TenantEmailSetting> TenantEmailSettings { get; set; }
    public DbSet<TenantDocumentPreference> TenantDocumentPreferences { get; set; }
    public DbSet<ExchangeRate> ExchangeRates { get; set; }
    public DbSet<PurchaseRequest> PurchaseRequests { get; set; }
    public DbSet<PurchaseRequestItem> PurchaseRequestItems { get; set; }
    public DbSet<CustomerInvitation> CustomerInvitations { get; set; }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = _currentUserService?.TenantId;
        var userName = _currentUserService?.UserName ?? "System";

        var entries = ChangeTracker.Entries()
            .Where(e => e.State == EntityState.Added || e.State == EntityState.Modified || e.State == EntityState.Deleted)
            .ToList();

        var auditLogs = new List<AuditLog>();

        foreach (var entry in entries)
        {
            if (entry.Entity is AuditLog || entry.Entity is UserSession) continue;

            var entityName = entry.Entity.GetType().Name;
            var entityId = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey())?.CurrentValue?.ToString() ?? "Unknown";

            var oldValues = new Dictionary<string, object?>();
            var newValues = new Dictionary<string, object?>();

            foreach (var property in entry.Properties)
            {
                if (property.IsTemporary) continue;

                string propertyName = property.Metadata.Name;
                var isProtectedSecret = (entry.Entity is PaymentGatewaySetting || entry.Entity is TenantEmailSetting)
                    && (propertyName.EndsWith("Protected", StringComparison.Ordinal) || propertyName.Contains("Password", StringComparison.OrdinalIgnoreCase));

                switch (entry.State)
                {
                    case EntityState.Added:
                        newValues[propertyName] = isProtectedSecret ? "[REDACTED]" : property.CurrentValue;
                        break;

                    case EntityState.Deleted:
                        oldValues[propertyName] = isProtectedSecret ? "[REDACTED]" : property.OriginalValue;
                        break;

                    case EntityState.Modified:
                        if (property.IsModified)
                        {
                            oldValues[propertyName] = isProtectedSecret ? "[REDACTED]" : property.OriginalValue;
                            newValues[propertyName] = isProtectedSecret ? "[REDACTED]" : property.CurrentValue;
                        }
                        break;
                }
            }

            if (oldValues.Count == 0 && newValues.Count == 0) continue;

            auditLogs.Add(new AuditLog
            {
                TenantId = tenantId ?? 1,
                EntityName = entityName,
                EntityId = entityId,
                Action = entry.State.ToString().ToUpper(),
                UserName = userName,
                ActorUserId = _currentUserService?.UserId,
                ActorRole = _currentUserService?.Role,
                CorrelationId = _currentUserService?.CorrelationId,
                ResultStatus = "Success",
                Timestamp = DateTime.UtcNow,
                OldValues = oldValues.Count > 0 ? JsonSerializer.Serialize(oldValues) : null,
                NewValues = newValues.Count > 0 ? JsonSerializer.Serialize(newValues) : null,
                Changes = "Automated data mutation log"
            });
        }

        if (auditLogs.Any())
        {
            AuditLogs.AddRange(auditLogs);
        }

        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            foreach (var auditLog in auditLogs)
            {
                Entry(auditLog).State = EntityState.Detached;
            }
            throw;
        }
    }
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Name).HasMaxLength(256).IsRequired();
            entity.Property(t => t.TenantCode).HasMaxLength(64).IsRequired();
            entity.HasIndex(t => t.TenantCode).IsUnique();
            entity.Property(t => t.CompanyEmail).HasMaxLength(256);
            entity.Property(t => t.Phone).HasMaxLength(64);
            entity.Property(t => t.TaxId).HasMaxLength(64);
            entity.Property(t => t.BaseCurrencyCode).HasMaxLength(10).HasDefaultValue("INR").IsRequired();
            entity.Property(t => t.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(t => t.IsActive);

            entity.HasData(new Tenant
            {
                Id = 1,
                Name = "Default Company",
                TenantCode = "tenant-default",
                CompanyEmail = "admin@default.com",
                BaseCurrencyCode = "INR",
                Status = "Active",
                CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.CustomerCode).HasMaxLength(64).IsRequired();
            entity.Property(c => c.Name).HasMaxLength(256).IsRequired();
            entity.Property(c => c.Email).HasMaxLength(256).IsRequired();
            entity.Property(c => c.Phone).HasMaxLength(64);
            entity.Property(c => c.CompanyName).HasMaxLength(256);
            entity.Property(c => c.CustomerType).HasMaxLength(32).HasDefaultValue("Business").IsRequired();
            entity.Property(c => c.TaxId).HasMaxLength(64);
            entity.Property(c => c.IdentityDocumentPath).HasMaxLength(512);
            entity.Property(c => c.IdentityDocumentName).HasMaxLength(256);
            entity.Property(c => c.IdentityDocumentContentType).HasMaxLength(128);
            entity.Property(c => c.IdentityDocumentSizeBytes);
            entity.Property(c => c.IdentityDocumentCountry).HasMaxLength(128);
            entity.Property(c => c.Address).HasMaxLength(512);
            entity.Property(c => c.City).HasMaxLength(128);
            entity.Property(c => c.State).HasMaxLength(128);
            entity.Property(c => c.PostalCode).HasMaxLength(32);
            entity.Property(c => c.Country).HasMaxLength(128);
            entity.Property(c => c.Website).HasMaxLength(256);
            entity.Property(c => c.Notes).HasMaxLength(1000);
            entity.Property(c => c.Currency).HasMaxLength(10).HasDefaultValue("INR");
            entity.Property(c => c.PaymentTerms).HasMaxLength(64);
            entity.Property(c => c.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(c => c.IsActive);
            entity.Property(c => c.RowVersion).IsRowVersion();

            entity.HasOne(c => c.Tenant)
                  .WithMany()
                  .HasForeignKey(c => c.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(c => new { c.TenantId, c.CustomerCode })
                  .IsUnique();
            entity.HasIndex(c => new { c.TenantId, c.Email });
            entity.HasIndex(c => new { c.TenantId, c.Status });
            entity.HasIndex(c => c.CreatedAtUtc);
        });

        modelBuilder.Entity<CustomerAddress>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.AddressType).HasMaxLength(32).IsRequired();
            entity.Property(a => a.AddressLine1).HasMaxLength(256).IsRequired();
            entity.Property(a => a.AddressLine2).HasMaxLength(256);
            entity.Property(a => a.City).HasMaxLength(128).IsRequired();
            entity.Property(a => a.State).HasMaxLength(128);
            entity.Property(a => a.PostalCode).HasMaxLength(32);
            entity.Property(a => a.Country).HasMaxLength(128).IsRequired();
            entity.Property(a => a.IsDefaultStatus).HasColumnName("IsDefault").HasMaxLength(16).HasDefaultValue("Non-Default").IsRequired();
            entity.Ignore(a => a.IsDefault);

            entity.HasOne(a => a.Customer)
                  .WithMany(c => c.Addresses)
                  .HasForeignKey(a => a.CustomerId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.Tenant)
                  .WithMany()
                  .HasForeignKey(a => a.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(a => new { a.TenantId, a.CustomerId });
            entity.HasIndex(a => new { a.CustomerId, a.AddressType });
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Email).HasMaxLength(256).IsRequired();
            entity.Property(u => u.Username).HasMaxLength(256);
            entity.Property(u => u.Name).HasMaxLength(256);
            entity.Property(u => u.ApplicationId).HasMaxLength(128);
            entity.Property(u => u.IdentityType).HasMaxLength(32).HasDefaultValue("Platform").IsRequired();
            entity.Property(u => u.ExternalProvider).HasMaxLength(64);
            entity.Property(u => u.ExternalSubjectId).HasMaxLength(128);
            entity.Property(u => u.ExternalScopes).HasMaxLength(500);
            entity.Property(u => u.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(u => u.IsActive);
            entity.Property(u => u.RolesString).HasColumnName("Roles").HasMaxLength(256).HasDefaultValue("User").IsRequired();
            entity.Ignore(u => u.Roles);
            entity.Ignore(u => u.RolesJson);
            entity.Property(u => u.PermissionsString).HasColumnName("Permissions").HasMaxLength(4000).HasDefaultValue("billing.view,billing.create").IsRequired();
            entity.Ignore(u => u.Permissions);
            entity.Ignore(u => u.PermissionsJson);

            entity.HasOne(u => u.Tenant)
                  .WithMany(t => t.Users)
                  .HasForeignKey(u => u.TenantId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasMany(u => u.Sessions)
                  .WithOne(s => s.User)
                  .HasForeignKey(s => s.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Name).HasMaxLength(64).IsRequired();
            entity.Property(r => r.Description).HasMaxLength(256);
            entity.Property(r => r.IsSystemRole).HasDefaultValue(false);

            entity.HasOne(r => r.Tenant)
                  .WithMany()
                  .HasForeignKey(r => r.TenantId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(r => new { r.TenantId, r.Name }).IsUnique();
        });

        modelBuilder.Entity<Permission>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Code).HasMaxLength(64).IsRequired();
            entity.Property(p => p.Name).HasMaxLength(128).IsRequired();
            entity.Property(p => p.Module).HasMaxLength(64).IsRequired();
            entity.Property(p => p.Description).HasMaxLength(256);

            entity.HasIndex(p => p.Code).IsUnique();
        });

        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.HasKey(rp => new { rp.RoleId, rp.PermissionId });

            entity.HasOne(rp => rp.Role)
                  .WithMany(r => r.RolePermissions)
                  .HasForeignKey(rp => rp.RoleId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(rp => rp.Permission)
                  .WithMany(p => p.RolePermissions)
                  .HasForeignKey(rp => rp.PermissionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserSession>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Id).ValueGeneratedOnAdd();
            entity.Property(s => s.RefreshTokenHash).HasMaxLength(128).IsRequired();
            entity.Property(s => s.UserAgent).HasMaxLength(512);
            entity.Property(s => s.DeviceInfo).HasMaxLength(256);
            entity.Property(s => s.RevocationReason).HasMaxLength(256);
            entity.Property(s => s.ReplacedByTokenHash).HasMaxLength(128);

            entity.HasIndex(s => s.RefreshTokenHash)
                  .IsUnique();

            entity.HasIndex(s => new { s.UserId, s.IsRevoked });
            entity.HasIndex(s => s.SessionExpiresAtUtc);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.EntityName).HasMaxLength(100).IsRequired();
            entity.Property(e => e.EntityId).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Action).HasMaxLength(50).IsRequired();
            entity.Property(e => e.UserName).HasMaxLength(200);
            entity.Property(e => e.Changes).HasColumnType("text");
            entity.Property(e => e.Timestamp)
                  .HasConversion(
                      v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
                      v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(e => e.Tenant)
                  .WithMany()
                  .HasForeignKey(e => e.TenantId)
                  .IsRequired(false)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(e => new { e.TenantId, e.CustomerId })
                  .HasDatabaseName("IX_AuditLogs_TenantId_CustomerId");

            entity.HasIndex(e => new { e.TenantId, e.Timestamp })
                  .HasDatabaseName("IX_AuditLogs_TenantId_Timestamp");

            entity.HasIndex(e => new { e.TenantId, e.EntityName, e.EntityId })
                  .HasDatabaseName("IX_AuditLogs_TenantId_Entity");
        });

        modelBuilder.Entity<ProductCategory>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Name).HasMaxLength(128).IsRequired();
            entity.Property(c => c.Description).HasMaxLength(500);
            entity.Property(c => c.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(c => c.IsActive);

            entity.HasOne(c => c.Tenant)
                  .WithMany()
                  .HasForeignKey(c => c.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(c => new { c.TenantId, c.Name });
            entity.HasIndex(c => c.TenantId);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.ProductCode).HasMaxLength(64).IsRequired();
            entity.Property(p => p.Name).HasMaxLength(256).IsRequired();
            entity.Property(p => p.Description).HasMaxLength(1000);
            entity.Property(p => p.Type).HasMaxLength(32).HasDefaultValue("Product").IsRequired();
            entity.Property(p => p.Unit).HasMaxLength(32).HasDefaultValue("unit").IsRequired();
            entity.Property(p => p.Price).HasPrecision(18, 2);
            entity.Property(p => p.Currency).HasMaxLength(10).HasDefaultValue("INR").IsRequired();
            entity.Property(p => p.TaxCategory).HasMaxLength(64);
            entity.Property(p => p.HsnSacCode).HasMaxLength(32);
            entity.Property(p => p.DiscountAllowed)
                  .HasConversion(
                      v => v ? "Yes" : "No",
                      v => v != null && (v.Equals("Yes", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)))
                  .HasMaxLength(10)
                  .HasColumnType("varchar(10)")
                  .HasDefaultValue(true);
            entity.Property(p => p.DiscountPercent).HasPrecision(5, 2).HasDefaultValue(0.00m);
            entity.Property(p => p.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Property(p => p.ImageUrl).HasMaxLength(1000);
            entity.Property(p => p.IsVisibleToCustomers).HasDefaultValue(true);
            entity.Property(p => p.IsSubscriptionEnabled).HasDefaultValue(false);
            entity.HasIndex(p => new { p.TenantId, p.ExternalApplicationId });
            entity.HasOne(p => p.ExternalApplication)
                  .WithMany()
                  .HasForeignKey(p => p.ExternalApplicationId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.Ignore(p => p.IsActive);
            entity.Property(p => p.RowVersion).IsRowVersion();

            entity.HasOne(p => p.Tenant)
                  .WithMany()
                  .HasForeignKey(p => p.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.Property(p => p.Category).HasMaxLength(128);

            entity.HasOne(p => p.ProductCategory)
                  .WithMany(c => c.Products)
                  .HasForeignKey(p => p.CategoryId)
                  .OnDelete(DeleteBehavior.SetNull);

            // IBMSBE-007: Unique Product Code per tenant & Category foreign key/indexes
            entity.HasIndex(p => new { p.TenantId, p.ProductCode })
                  .IsUnique();
            entity.HasIndex(p => new { p.TenantId, p.CategoryId });
            entity.HasIndex(p => new { p.TenantId, p.Status });
            entity.HasIndex(p => p.CreatedAtUtc);
        });

        modelBuilder.Entity<ServicePricingPlan>(entity =>
        {
            entity.HasKey(sp => sp.Id);
            entity.Property(sp => sp.BillingCycle).HasMaxLength(32).IsRequired();
            entity.Property(sp => sp.Price).HasPrecision(18, 2);
            entity.Property(sp => sp.CurrencyCode).HasMaxLength(10).HasDefaultValue("INR").IsRequired();
            entity.Property(sp => sp.TaxCategory).HasMaxLength(64);
            entity.Property(sp => sp.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();

            entity.HasOne(sp => sp.Service)
                  .WithMany(p => p.PricingPlans)
                  .HasForeignKey(sp => sp.ServiceId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(sp => sp.Tenant)
                  .WithMany()
                  .HasForeignKey(sp => sp.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(sp => sp.TaxRate)
                  .WithMany()
                  .HasForeignKey(sp => sp.TaxRateId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(sp => new { sp.ServiceId, sp.BillingCycle, sp.CurrencyCode })
                  .IsUnique();
            entity.HasIndex(sp => new { sp.TenantId, sp.ServiceId });
        });

        modelBuilder.Entity<DiscountRule>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Code).HasMaxLength(64).IsRequired();
            entity.Property(d => d.Name).HasMaxLength(128).IsRequired();
            entity.Property(d => d.Description).HasMaxLength(500);
            entity.Property(d => d.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(d => d.Scope).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(d => d.Value).HasPrecision(18, 2);
            entity.Property(d => d.MinInvoiceAmount).HasPrecision(18, 2);
            entity.Property(d => d.MaxDiscountAmount).HasPrecision(18, 2);
            entity.Property(d => d.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(d => d.IsActive);
            entity.Property(d => d.ApplicableRole).HasMaxLength(64);
            entity.Property(d => d.RowVersion).IsRowVersion();

            entity.HasOne(d => d.Tenant)
                  .WithMany()
                  .HasForeignKey(d => d.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(d => new { d.TenantId, d.Code }).IsUnique();
            entity.HasIndex(d => new { d.TenantId, d.Status });
            entity.HasIndex(d => d.CreatedAtUtc);
        });

        modelBuilder.Entity<TaxRate>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Name).HasMaxLength(128).IsRequired();
            entity.Property(r => r.Code).HasMaxLength(64).IsRequired();
            entity.Property(r => r.TaxType).HasMaxLength(32).HasDefaultValue("GST").IsRequired();
            entity.Property(r => r.Rate).HasPrecision(5, 2).HasDefaultValue(0.00m);
            entity.Property(r => r.Description).HasMaxLength(500);
            entity.Property(r => r.IsCompound).HasDefaultValue(false);
            entity.Property(r => r.IsInclusive).HasDefaultValue(false);
            entity.Property(r => r.ApplicationLevel).HasMaxLength(32).HasDefaultValue("Item").IsRequired();
            entity.Property(r => r.Priority).HasDefaultValue(1);
            entity.Property(r => r.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(r => r.IsActive);
            entity.Property(r => r.RowVersion).IsRowVersion();

            entity.HasOne(r => r.Tenant)
                  .WithMany()
                  .HasForeignKey(r => r.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(r => new { r.TenantId, r.Code }).IsUnique();
            entity.HasIndex(r => new { r.TenantId, r.TaxType });
            entity.HasIndex(r => new { r.TenantId, r.Status });
            entity.HasIndex(r => r.Priority);
            entity.HasIndex(r => r.CreatedAtUtc);
        });

        modelBuilder.Entity<TaxSetting>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.IsTaxEnabled).HasDefaultValue(true);
            entity.Property(s => s.DefaultTaxCalculation).HasMaxLength(32).HasDefaultValue("Exclusive").IsRequired();
            entity.Property(s => s.PricesIncludeTax).HasDefaultValue(false);
            entity.Property(s => s.TaxRegistrationNumber).HasMaxLength(64);
            entity.Property(s => s.TaxNumberLabel).HasMaxLength(32).HasDefaultValue("GSTIN").IsRequired();
            entity.Property(s => s.EnableMultipleTaxes).HasDefaultValue(true);
            entity.Property(s => s.State).HasMaxLength(128);
            entity.Property(s => s.RowVersion).IsRowVersion();

            entity.HasOne(s => s.Tenant)
                  .WithMany()
                  .HasForeignKey(s => s.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(s => s.TenantId).IsUnique();
        });

        modelBuilder.Entity<ChargeConfiguration>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Name).HasMaxLength(128).IsRequired();
            entity.Property(c => c.Code).HasMaxLength(64).IsRequired();
            entity.Property(c => c.Description).HasMaxLength(500);
            entity.Property(c => c.ChargeType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(c => c.CalculationType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(c => c.Amount).HasPrecision(18, 2);
            entity.Property(c => c.MinInvoiceAmount).HasPrecision(18, 2);
            entity.Property(c => c.MaxChargeAmount).HasPrecision(18, 2);
            entity.Property(c => c.IsTaxable).HasDefaultValue(true);
            entity.Property(c => c.TaxCategory).HasMaxLength(64);
            entity.Property(c => c.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(c => c.IsActive);
            entity.Property(c => c.RowVersion).IsRowVersion();

            entity.HasOne(c => c.Tenant)
                  .WithMany()
                  .HasForeignKey(c => c.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
            entity.HasIndex(c => new { c.TenantId, c.Status });
            entity.HasIndex(c => c.CreatedAtUtc);
        });

        modelBuilder.Entity<NumberingSetting>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.DocumentType).HasMaxLength(64).IsRequired();
            entity.Property(s => s.Prefix).HasMaxLength(32).HasDefaultValue("INV-").IsRequired();
            entity.Property(s => s.Suffix).HasMaxLength(32).HasDefaultValue(string.Empty);
            entity.Property(s => s.Tokens).HasMaxLength(64).HasDefaultValue("{YEAR}-").IsRequired();
            entity.Property(s => s.SequenceLength).HasDefaultValue(4).IsRequired();
            entity.Property(s => s.NextNumber).HasDefaultValue(1).IsRequired();
            entity.Property(s => s.ResetPolicy).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(s => s.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Ignore(s => s.IsActive);
            entity.Property(s => s.RowVersion).IsRowVersion();

            entity.HasOne(s => s.Tenant)
                  .WithMany()
                  .HasForeignKey(s => s.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(s => new { s.TenantId, s.DocumentType }).IsUnique();
            entity.HasIndex(s => new { s.TenantId, s.Status });
        });

        modelBuilder.Entity<DiscountSetting>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Property(s => s.MaximumType).HasMaxLength(32).HasDefaultValue("Percentage").IsRequired();
            entity.Property(s => s.MaximumValue).HasPrecision(18, 2).HasDefaultValue(50.00m);
            entity.Property(s => s.DiscountType).HasMaxLength(32).HasDefaultValue("Percentage").IsRequired();
            entity.Property(s => s.ApplicationLevel).HasMaxLength(32).HasDefaultValue("Invoice Level").IsRequired();
            entity.Property(s => s.AllowLineLevel).HasDefaultValue(true);
            entity.Property(s => s.AllowInvoiceLevel).HasDefaultValue(true);
            entity.Property(s => s.EnforceMaximum).HasDefaultValue(true);
            entity.Property(s => s.AllowManualOverride).HasDefaultValue(true);
            entity.Property(s => s.RequireOverrideReason).HasDefaultValue(true);
            entity.Property(s => s.MinimumReasonLength).HasDefaultValue(10);
            entity.Property(s => s.RowVersion).IsRowVersion();

            entity.HasOne(s => s.Tenant)
                  .WithMany()
                  .HasForeignKey(s => s.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(s => s.TenantId).IsUnique();
        });

        modelBuilder.Entity<Quotation>(entity =>
        {
            entity.HasKey(q => q.Id);
            entity.Property(q => q.QuoteNumber).HasMaxLength(64).IsRequired();
            entity.HasIndex(q => new { q.TenantId, q.QuoteNumber }).IsUnique();
            entity.Property(q => q.Status).HasConversion<int>().IsRequired();
            entity.Property(q => q.Reference).HasMaxLength(128);
            entity.Property(q => q.Subtotal).HasPrecision(18, 2);
            entity.Property(q => q.DiscountAmount).HasPrecision(18, 2);
            entity.Property(q => q.TaxAmount).HasPrecision(18, 2);
            entity.Property(q => q.ChargesAmount).HasPrecision(18, 2);
            entity.Property(q => q.TotalAmount).HasPrecision(18, 2);
            entity.Property(q => q.BaseCurrencyCode).HasMaxLength(10).HasDefaultValue("INR").IsRequired();
            entity.Property(q => q.CurrencyCode).HasMaxLength(10).HasDefaultValue("INR").IsRequired();
            entity.Property(q => q.ExchangeRate).HasPrecision(18, 8).HasDefaultValue(1m);
            entity.Property(q => q.OriginalSubtotal).HasPrecision(18, 2);
            entity.Property(q => q.ConvertedSubtotal).HasPrecision(18, 2);
            entity.Property(q => q.OriginalDiscountAmount).HasPrecision(18, 2);
            entity.Property(q => q.ConvertedDiscountAmount).HasPrecision(18, 2);
            entity.Property(q => q.OriginalTaxAmount).HasPrecision(18, 2);
            entity.Property(q => q.ConvertedTaxAmount).HasPrecision(18, 2);
            entity.Property(q => q.OriginalChargesAmount).HasPrecision(18, 2);
            entity.Property(q => q.ConvertedChargesAmount).HasPrecision(18, 2);
            entity.Property(q => q.OriginalTotalAmount).HasPrecision(18, 2);
            entity.Property(q => q.ConvertedTotalAmount).HasPrecision(18, 2);
            entity.Property(q => q.ExchangeRateProvider).HasMaxLength(128);
            entity.Property(q => q.PublicActionToken).HasMaxLength(64);
            entity.Property(q => q.CustomerDecision).HasMaxLength(32);
            entity.Property(q => q.CustomerDecisionReason).HasMaxLength(1000);
            entity.Property(q => q.PurchaseRequestId);
            entity.HasIndex(q => new { q.TenantId, q.PurchaseRequestId });
            entity.Property(q => q.TemplateId);
            entity.Property(q => q.TemplateVersionId);
            entity.Property(q => q.TemplateConfigJson);
            entity.HasIndex(q => new { q.TenantId, q.PublicActionToken });
            entity.Property(q => q.RowVersion).IsRowVersion();

            entity.HasOne(q => q.Tenant)
                  .WithMany()
                  .HasForeignKey(q => q.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(q => q.Customer)
                  .WithMany()
                  .HasForeignKey(q => q.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(q => q.Items)
                  .WithOne(i => i.Quotation)
                  .HasForeignKey(i => i.QuotationId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(q => q.Communications)
                  .WithOne(c => c.Quotation)
                  .HasForeignKey(c => c.QuotationId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<QuotationItem>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.Description).HasMaxLength(500).IsRequired();
            entity.Property(i => i.Quantity).HasPrecision(18, 4);
            entity.Property(i => i.UnitPrice).HasPrecision(18, 2);
            entity.Property(i => i.DiscountType).HasMaxLength(32);
            entity.Property(i => i.DiscountRate).HasPrecision(18, 2);
            entity.Property(i => i.DiscountAmount).HasPrecision(18, 2);
            entity.Property(i => i.TaxType).HasMaxLength(32);
            entity.Property(i => i.TaxRate).HasPrecision(18, 2);
            entity.Property(i => i.TaxAmount).HasPrecision(18, 2);
            entity.Property(i => i.TotalAmount).HasPrecision(18, 2);
            entity.Property(i => i.OriginalUnitPrice).HasPrecision(18, 2);
            entity.Property(i => i.OriginalDiscountAmount).HasPrecision(18, 2);
            entity.Property(i => i.OriginalTaxAmount).HasPrecision(18, 2);
            entity.Property(i => i.OriginalTotalAmount).HasPrecision(18, 2);
            entity.Property(i => i.HSNSAC).HasMaxLength(64);
            entity.Property(i => i.BillingCycle).HasMaxLength(32);

            entity.HasOne(i => i.Product)
                  .WithMany()
                  .HasForeignKey(i => i.ProductId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<QuotationCommunication>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.CommunicationType).HasMaxLength(64).IsRequired();
            entity.Property(c => c.Recipient).HasMaxLength(256).IsRequired();
            entity.Property(c => c.Subject).HasMaxLength(256).IsRequired();
            entity.Property(c => c.Status).HasMaxLength(64).IsRequired();
            entity.Property(c => c.SentBy).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasKey(inv => inv.Id);
            entity.Property(inv => inv.InvoiceNumber).HasMaxLength(64).IsRequired();
            entity.HasIndex(inv => new { inv.TenantId, inv.InvoiceNumber }).IsUnique();
            entity.Property(inv => inv.Status).HasMaxLength(32).HasDefaultValue("Draft").IsRequired();
            entity.Property(inv => inv.Reference).HasMaxLength(128);
            entity.Property(inv => inv.IncludePayOnlineButton).HasDefaultValue(true);
            entity.Property(inv => inv.MinimumPaymentAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.MinimumPaymentPercentage).HasPrecision(5, 2);
            entity.Ignore(inv => inv.OnlinePaymentEnabled);
            entity.Ignore(inv => inv.PaymentMode);
            entity.Property(inv => inv.Subtotal).HasPrecision(18, 2);
            entity.Property(inv => inv.DiscountAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.TaxAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.ChargesAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.TotalAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.BaseCurrencyCode).HasMaxLength(10).HasDefaultValue("INR").IsRequired();
            entity.Property(inv => inv.ExchangeRate).HasPrecision(18, 8).HasDefaultValue(1m);
            entity.Property(inv => inv.OriginalSubtotal).HasPrecision(18, 2);
            entity.Property(inv => inv.ConvertedSubtotal).HasPrecision(18, 2);
            entity.Property(inv => inv.OriginalDiscountAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.ConvertedDiscountAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.OriginalTaxAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.ConvertedTaxAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.OriginalChargesAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.ConvertedChargesAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.OriginalTotalAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.ConvertedTotalAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.ExchangeRateProvider).HasMaxLength(128);
            entity.Property(inv => inv.PaidAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.CreditedAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.BalanceAmount).HasPrecision(18, 2);
            entity.Property(inv => inv.RowVersion).IsRowVersion();

            entity.HasOne(inv => inv.Tenant)
                  .WithMany()
                  .HasForeignKey(inv => inv.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(inv => inv.Customer)
                  .WithMany(c => c.Invoices)
                  .HasForeignKey(inv => inv.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(inv => inv.Items)
                  .WithOne(i => i.Invoice)
                  .HasForeignKey(i => i.InvoiceId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InvoiceItem>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.Description).HasMaxLength(500).IsRequired();
            entity.Property(i => i.Quantity).HasPrecision(18, 4);
            entity.Property(i => i.UnitPrice).HasPrecision(18, 2);
            entity.Property(i => i.DiscountType).HasMaxLength(32);
            entity.Property(i => i.DiscountRate).HasPrecision(18, 2);
            entity.Property(i => i.DiscountAmount).HasPrecision(18, 2);
            entity.Property(i => i.TaxType).HasMaxLength(32);
            entity.Property(i => i.TaxRate).HasPrecision(18, 2);
            entity.Property(i => i.TaxAmount).HasPrecision(18, 2);
            entity.Property(i => i.TotalAmount).HasPrecision(18, 2);
            entity.Property(i => i.OriginalUnitPrice).HasPrecision(18, 2);
            entity.Property(i => i.OriginalDiscountAmount).HasPrecision(18, 2);
            entity.Property(i => i.OriginalTaxAmount).HasPrecision(18, 2);
            entity.Property(i => i.OriginalTotalAmount).HasPrecision(18, 2);
            entity.Property(i => i.HSNSAC).HasMaxLength(64);
            entity.Property(i => i.BillingCycle).HasMaxLength(32);

            entity.HasOne(i => i.Product)
                  .WithMany()
                  .HasForeignKey(i => i.ProductId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<InvoiceTemplate>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Name).HasMaxLength(100).IsRequired();
            entity.Property(t => t.Description).HasMaxLength(500);
            entity.Property(t => t.CreatedBy).HasMaxLength(200);
            entity.Property(t => t.UpdatedBy).HasMaxLength(200);
            entity.Property(t => t.RowVersion).IsRowVersion();

            entity.HasIndex(t => new { t.TenantId, t.Name }).IsUnique();
            entity.HasIndex(t => new { t.TenantId, t.Status });
            entity.HasIndex(t => new { t.TenantId, t.Style });

            entity.HasMany(t => t.Versions)
                  .WithOne(v => v.Template)
                  .HasForeignKey(v => v.TemplateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TemplateVersion>(entity =>
        {
            entity.HasKey(v => v.Id);
            entity.Property(v => v.VersionDescription).HasMaxLength(500);
            entity.Property(v => v.CreatedBy).HasMaxLength(200);

            entity.HasIndex(v => new { v.TenantId, v.TemplateId, v.VersionNumber }).IsUnique();
            entity.HasIndex(v => new { v.TenantId, v.Status });
        });

        modelBuilder.Entity<InvoiceSnapshot>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.InvoiceNumber).HasMaxLength(64).IsRequired();
            entity.Property(s => s.CreatedBy).HasMaxLength(200);

            entity.HasIndex(s => new { s.TenantId, s.InvoiceId }).IsUnique();
            entity.HasIndex(s => new { s.TenantId, s.InvoiceNumber });

            entity.HasOne(s => s.TemplateVersion)
                  .WithMany()
                  .HasForeignKey(s => s.TemplateVersionId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GeneratedDocument>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.Property(d => d.DocumentType).HasMaxLength(50).IsRequired();
            entity.Property(d => d.StoragePath).HasMaxLength(500).IsRequired();
            entity.Property(d => d.FileName).HasMaxLength(255).IsRequired();
            entity.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(d => d.ChecksumSha256).HasMaxLength(64);
            entity.Property(d => d.Status).HasMaxLength(50).IsRequired();

            entity.HasIndex(d => new { d.TenantId, d.InvoiceId });
            entity.HasIndex(d => new { d.TenantId, d.DocumentType });
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.PaymentNumber).HasMaxLength(64).IsRequired();
            entity.Property(p => p.Amount).HasPrecision(18, 2);
            entity.Property(p => p.AllocatedAmount).HasPrecision(18, 2);
            entity.Property(p => p.Currency).HasMaxLength(10).HasDefaultValue("INR").IsRequired();
            entity.Property(p => p.Method).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(p => p.CustomMethodName).HasMaxLength(64);
            entity.Property(p => p.Reference).HasMaxLength(128);
            entity.Property(p => p.BankName).HasMaxLength(128);
            entity.Property(p => p.AccountLabel).HasMaxLength(128);
            entity.Property(p => p.UpiPayerMetadata).HasMaxLength(128);
            entity.Property(p => p.ChequeNumber).HasMaxLength(64);
            entity.Property(p => p.ClearingStatus).HasMaxLength(32);
            entity.Property(p => p.ProviderName).HasMaxLength(64);
            entity.Property(p => p.ProviderTransactionId).HasMaxLength(128);
            entity.Property(p => p.CallbackStatus).HasMaxLength(64);
            entity.Property(p => p.MethodDetailsJson).HasMaxLength(2000);
            entity.Property(p => p.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(p => p.Notes).HasMaxLength(1000);
            entity.Property(p => p.IdempotencyKey).HasMaxLength(128);
            entity.Property(p => p.RequestPayloadHash).HasMaxLength(128);
            entity.Property(p => p.CreatedBy).HasMaxLength(200).IsRequired();
            entity.Property(p => p.ReversedBy).HasMaxLength(200);
            entity.Property(p => p.ReversalReason).HasMaxLength(500);
            entity.Ignore(p => p.IsReversible);
            entity.Property(p => p.RowVersion).IsRowVersion();

            entity.HasOne(p => p.Tenant)
                  .WithMany()
                  .HasForeignKey(p => p.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(p => p.Customer)
                  .WithMany()
                  .HasForeignKey(p => p.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(p => p.Allocations)
                  .WithOne(a => a.Payment)
                  .HasForeignKey(a => a.PaymentId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(p => new { p.TenantId, p.PaymentNumber }).IsUnique();
            entity.HasIndex(p => new { p.TenantId, p.IdempotencyKey });
            entity.HasIndex(p => new { p.TenantId, p.CustomerId });
            entity.HasIndex(p => new { p.TenantId, p.Status });
            entity.HasIndex(p => new { p.TenantId, p.PaymentDate });
        });

        modelBuilder.Entity<InvoicePaymentAllocation>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.AllocatedAmount).HasPrecision(18, 2);
            entity.Property(a => a.ReversedBy).HasMaxLength(200);
            entity.Property(a => a.ReversalReason).HasMaxLength(500);

            entity.HasOne(a => a.Invoice)
                  .WithMany(inv => inv.PaymentAllocations)
                  .HasForeignKey(a => a.InvoiceId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(a => new { a.TenantId, a.InvoiceId });
            entity.HasIndex(a => new { a.TenantId, a.PaymentId });
        });

        modelBuilder.Entity<CreditNote>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.CreditNoteNumber).HasMaxLength(64).IsRequired();
            entity.Property(c => c.IsCustomerRequest).HasDefaultValue(false);
            entity.Property(c => c.CustomerRequestIdempotencyKey).HasMaxLength(128);
            entity.Property(c => c.ApprovalRemarks).HasMaxLength(1000);
            entity.Property(c => c.CustomerAdditionalComments).HasMaxLength(1000);
            entity.Property(c => c.RejectionAdditionalRemarks).HasMaxLength(500);
            entity.Property(c => c.Type).HasMaxLength(32).HasDefaultValue("Full").IsRequired();
            entity.Property(c => c.Status).HasMaxLength(32).HasDefaultValue("Draft").IsRequired();
            entity.Property(c => c.Reason).HasMaxLength(250).IsRequired();
            entity.Property(c => c.Notes).HasMaxLength(1000);
            entity.Property(c => c.Subtotal).HasPrecision(18, 2);
            entity.Property(c => c.TaxAmount).HasPrecision(18, 2);
            entity.Property(c => c.TotalAmount).HasPrecision(18, 2);
            entity.Property(c => c.RefundedAmount).HasPrecision(18, 2);
            entity.Property(c => c.RemainingRefundableAmount).HasPrecision(18, 2);
            entity.Property(c => c.CreatedBy).HasMaxLength(200).IsRequired();
            entity.Property(c => c.ApprovedBy).HasMaxLength(200);
            entity.Property(c => c.RejectionReason).HasMaxLength(500);
            entity.Property(c => c.RejectedBy).HasMaxLength(200);
            entity.Property(c => c.IssuedBy).HasMaxLength(200);
            entity.Property(c => c.CancelledBy).HasMaxLength(200);
            entity.Property(c => c.CancellationReason).HasMaxLength(500);
            entity.Property(c => c.RowVersion).IsRowVersion();

            entity.HasOne(c => c.Tenant)
                  .WithMany()
                  .HasForeignKey(c => c.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.Customer)
                  .WithMany()
                  .HasForeignKey(c => c.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.Invoice)
                  .WithMany(inv => inv.CreditNotes)
                  .HasForeignKey(c => c.InvoiceId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(c => c.Items)
                  .WithOne(i => i.CreditNote)
                  .HasForeignKey(i => i.CreditNoteId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(c => c.Refunds)
                  .WithOne(r => r.CreditNote)
                  .HasForeignKey(r => r.CreditNoteId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(c => new { c.TenantId, c.CreditNoteNumber }).IsUnique();
            entity.HasIndex(c => new { c.TenantId, c.InvoiceId });
            entity.HasIndex(c => new { c.TenantId, c.CustomerId });
            entity.HasIndex(c => new { c.TenantId, c.CustomerId, c.InvoiceId, c.CustomerRequestIdempotencyKey }).IsUnique();
            entity.HasIndex(c => new { c.TenantId, c.Status });
            entity.HasIndex(c => new { c.TenantId, c.CreditDate });
        });

        modelBuilder.Entity<CreditNoteItem>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.Description).HasMaxLength(500).IsRequired();
            entity.Property(i => i.Quantity).HasPrecision(18, 4);
            entity.Property(i => i.UnitPrice).HasPrecision(18, 2);
            entity.Property(i => i.DiscountAmount).HasPrecision(18, 2);
            entity.Property(i => i.TaxType).HasMaxLength(32);
            entity.Property(i => i.TaxRate).HasPrecision(18, 2);
            entity.Property(i => i.TaxAmount).HasPrecision(18, 2);
            entity.Property(i => i.TotalAmount).HasPrecision(18, 2);
            entity.Property(i => i.HSNSAC).HasMaxLength(64);

            entity.HasOne(i => i.Product)
                  .WithMany()
                  .HasForeignKey(i => i.ProductId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(i => i.InvoiceItem)
                  .WithMany()
                  .HasForeignKey(i => i.InvoiceItemId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CreditNoteRefund>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.RefundNumber).HasMaxLength(64).IsRequired();
            entity.Property(r => r.RefundAmount).HasPrecision(18, 2);
            entity.Property(r => r.PaymentMethod).HasMaxLength(50).IsRequired();
            entity.Property(r => r.ReferenceNumber).HasMaxLength(100);
            entity.Property(r => r.Notes).HasMaxLength(500);
            entity.Property(r => r.ProcessedBy).HasMaxLength(200).IsRequired();

            entity.HasIndex(r => new { r.TenantId, r.RefundNumber }).IsUnique();
            entity.HasIndex(r => new { r.TenantId, r.CreditNoteId });
        });

        modelBuilder.Entity<NotificationTemplate>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.EventType).HasMaxLength(64).IsRequired();
            entity.Property(t => t.Channel).HasMaxLength(32).HasDefaultValue("Email").IsRequired();
            entity.Property(t => t.Name).HasMaxLength(128).IsRequired();
            entity.Property(t => t.Description).HasMaxLength(256);
            entity.Property(t => t.SubjectTemplate).HasMaxLength(500).IsRequired();
            entity.Property(t => t.BodyTemplate).IsRequired();
            entity.Property(t => t.IsActive).HasDefaultValue(true);
            entity.HasIndex(t => new { t.TenantId, t.EventType, t.Channel });
        });

        modelBuilder.Entity<NotificationLog>(entity =>
        {
            entity.HasKey(l => l.Id);
            entity.Property(l => l.EventType).HasMaxLength(64).IsRequired();
            entity.Property(l => l.EntityType).HasMaxLength(64).IsRequired();
            entity.Property(l => l.Channel).HasMaxLength(32).HasDefaultValue("Email").IsRequired();
            entity.Property(l => l.Recipient).HasMaxLength(256).IsRequired();
            entity.Property(l => l.Subject).HasMaxLength(500).IsRequired();
            entity.Property(l => l.Status).HasMaxLength(32).HasDefaultValue("Sent").IsRequired();
            entity.Property(l => l.RetryCount).HasDefaultValue(0);
            entity.Property(l => l.FailureReason).HasMaxLength(1000);
            entity.Property(l => l.SentBy).HasMaxLength(100);
            entity.HasIndex(l => new { l.TenantId, l.EntityType, l.EntityId });
            entity.HasIndex(l => new { l.TenantId, l.Status });
            entity.HasIndex(l => new { l.TenantId, l.SentAtUtc });
        });

        modelBuilder.Entity<InAppNotification>(entity =>
        {
            entity.HasKey(n => n.Id);
            entity.Property(n => n.EventType).HasMaxLength(64).IsRequired();
            entity.Property(n => n.EventDeduplicationId).HasMaxLength(128).IsRequired();
            entity.Property(n => n.Title).HasMaxLength(200).IsRequired();
            entity.Property(n => n.Message).HasMaxLength(2000).IsRequired();
            entity.Property(n => n.ActionModule).HasMaxLength(32);
            entity.Property(n => n.ActionEntityId).HasMaxLength(64);
            entity.Property(n => n.IsRead).HasDefaultValue(false);
            entity.Property(n => n.CreatedAtUtc).IsRequired();

            entity.HasOne(n => n.Tenant)
                  .WithMany()
                  .HasForeignKey(n => n.TenantId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(n => n.RecipientUser)
                  .WithMany()
                  .HasForeignKey(n => n.RecipientUserId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(n => new { n.TenantId, n.RecipientUserId, n.CreatedAtUtc, n.Id })
                  .HasDatabaseName("IX_InAppNotifications_Tenant_Recipient_Created_Id");

            entity.HasIndex(n => new { n.TenantId, n.RecipientUserId, n.IsRead })
                  .HasDatabaseName("IX_InAppNotifications_Tenant_Recipient_IsRead");

            entity.HasIndex(n => new { n.TenantId, n.RecipientUserId, n.EventDeduplicationId })
                  .IsUnique()
                  .HasDatabaseName("IX_InAppNotifications_Tenant_Recipient_Dedup");
        });

        modelBuilder.Entity<IntegrationApplication>(entity =>
        {
            entity.ToTable("integrationapplications");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Name).HasMaxLength(150).IsRequired();
            entity.Property(a => a.Description).HasMaxLength(500);
            entity.Property(a => a.ClientId).HasMaxLength(100).IsRequired();
            entity.Property(a => a.ClientSecretHash).HasMaxLength(256).IsRequired();
            entity.Property(a => a.FeatureFlagsJson).HasColumnType("longtext");
            entity.Property(a => a.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.HasIndex(a => new { a.TenantId, a.ClientId }).IsUnique();
            entity.HasOne(a => a.Tenant).WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Webhook>(entity =>
        {
            entity.ToTable("webhooks");
            entity.HasKey(w => w.Id);
            entity.Property(w => w.Name).HasMaxLength(150).IsRequired();
            entity.Property(w => w.TargetUrl).HasMaxLength(1000).IsRequired();
            entity.Property(w => w.SecretKey).HasMaxLength(512).IsRequired();
            entity.Property(w => w.SubscribedEventsJson).HasColumnType("longtext");
            entity.Property(w => w.CustomHeadersJson).HasColumnType("longtext");
            entity.Property(w => w.PayloadFormat).HasMaxLength(50).HasDefaultValue("Standard").IsRequired();
            entity.Property(w => w.CustomTemplateJson).HasColumnType("longtext");
            entity.Property(w => w.Status).HasMaxLength(32).HasDefaultValue("Active").IsRequired();
            entity.Property(w => w.ConsecutiveFailureCount).HasDefaultValue(0);
            entity.HasIndex(w => new { w.TenantId, w.Status });
            entity.HasOne(w => w.Tenant).WithMany().HasForeignKey(w => w.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(w => w.Application).WithMany(a => a.Webhooks).HasForeignKey(w => w.ApplicationId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<WebhookDelivery>(entity =>
        {
            entity.ToTable("webhookdeliveries");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.EventId).HasMaxLength(64).IsRequired();
            entity.Property(d => d.EventType).HasMaxLength(100).IsRequired();
            entity.Property(d => d.PayloadJson).HasColumnType("longtext").IsRequired();
            entity.Property(d => d.RequestHeadersJson).HasColumnType("longtext");
            entity.Property(d => d.ResponseBody).HasColumnType("longtext");
            entity.Property(d => d.Status).HasMaxLength(32).HasDefaultValue("Success").IsRequired();
            entity.Property(d => d.AttemptNumber).HasDefaultValue(1);
            entity.Property(d => d.MaxAttempts).HasDefaultValue(5);
            entity.Property(d => d.FailureReason).HasMaxLength(1000);
            entity.Property(d => d.LockedByInstance).HasMaxLength(100);
            entity.HasIndex(d => new { d.TenantId, d.WebhookId, d.Status });
            entity.HasIndex(d => new { d.TenantId, d.EventId });
            entity.HasIndex(d => new { d.WebhookId, d.EventId }).IsUnique();
            entity.HasIndex(d => new { d.Status, d.NextRetryUtc, d.LockedUntilUtc });
            entity.HasIndex(d => new { d.TenantId, d.CreatedAtUtc });
            entity.HasOne(d => d.Tenant).WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(d => d.Webhook).WithMany(w => w.Deliveries).HasForeignKey(d => d.WebhookId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outboxmessages");
            entity.HasKey(o => o.Id);
            entity.Property(o => o.EventId).HasMaxLength(64).IsRequired();
            entity.Property(o => o.EventType).HasMaxLength(100).IsRequired();
            entity.Property(o => o.PayloadJson).HasColumnType("longtext").IsRequired();
            entity.Property(o => o.Status).HasMaxLength(32).HasDefaultValue("Pending").IsRequired();
            entity.Property(o => o.RetryCount).HasDefaultValue(0);
            entity.Property(o => o.Error).HasMaxLength(1000);
            entity.Property(o => o.LockedByInstance).HasMaxLength(100);
            entity.HasIndex(o => new { o.TenantId, o.Status, o.CreatedAtUtc });
            entity.HasIndex(o => new { o.Status, o.LockedUntilUtc, o.CreatedAtUtc });
            entity.HasIndex(o => new { o.TenantId, o.EventId }).IsUnique();
            entity.HasOne(o => o.Tenant).WithMany().HasForeignKey(o => o.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExportJob>(entity =>
        {
            entity.ToTable("exportjobs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.JobType).HasMaxLength(64).IsRequired();
            entity.Property(e => e.ExportFormat).HasMaxLength(16).HasDefaultValue("CSV").IsRequired();
            entity.Property(e => e.Status).HasMaxLength(32).HasDefaultValue("Pending").IsRequired();
            entity.Property(e => e.ContentType).HasMaxLength(64).HasDefaultValue("text/csv").IsRequired();
            entity.Property(e => e.RequestedBy).HasMaxLength(100).HasDefaultValue("System").IsRequired();
            entity.Property(e => e.FileName).HasMaxLength(256);
            entity.Property(e => e.StoragePath).HasMaxLength(500);
            entity.Property(e => e.FilterParametersJson).HasColumnType("longtext");
            entity.Property(e => e.ErrorMessage).HasMaxLength(1000);
            entity.Property(e => e.TotalRecords).HasDefaultValue(0);
            entity.Property(e => e.ProcessedRecords).HasDefaultValue(0);

            entity.HasIndex(e => new { e.TenantId, e.Status });
            entity.HasIndex(e => new { e.TenantId, e.JobType });
            entity.HasIndex(e => new { e.TenantId, e.CreatedAtUtc });
            entity.HasOne(e => e.Tenant).WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CountrySetting>(entity =>
        {
            entity.ToTable("countrysettings");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId).IsUnique();
            entity.Property(e => e.CountriesJson).HasColumnType("longtext").IsRequired();
        });

        modelBuilder.Entity<ReminderSetting>(entity =>
        {
            entity.ToTable("remindersettings");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId).IsUnique();
            entity.Property(e => e.PartialPaymentReminderEnabled).HasDefaultValue(true);
            entity.Property(e => e.PartialPaymentIntervalValue).HasDefaultValue(7);
            entity.Property(e => e.PartialPaymentIntervalUnit).HasMaxLength(16).HasDefaultValue("Days").IsRequired();
            entity.Property(e => e.OverdueReminderEnabled).HasDefaultValue(true);
            entity.Property(e => e.OverdueReminderIntervalDays).HasDefaultValue(1);
            entity.Property(e => e.UpcomingDueReminderEnabled).HasDefaultValue(true);
            entity.Property(e => e.UpdatedBy).HasMaxLength(128);
            entity.HasOne(e => e.Tenant).WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PaymentGatewaySetting>(entity =>
        {
            entity.ToTable("paymentgatewaysettings");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId).IsUnique();
            entity.Property(e => e.Provider).HasMaxLength(64).HasDefaultValue("Razorpay").IsRequired();
            entity.Property(e => e.IsSandbox).HasDefaultValue(true);
            entity.Property(e => e.AllowTestSimulationTools).HasDefaultValue(true);
            entity.Property(e => e.RazorpayTestKeyId).HasMaxLength(128);
            entity.Property(e => e.RazorpayTestKeySecretProtected).HasMaxLength(1024);
            entity.Property(e => e.RazorpayTestWebhookSecretProtected).HasMaxLength(1024);
            entity.Property(e => e.RazorpayLiveKeyId).HasMaxLength(128);
            entity.Property(e => e.RazorpayLiveKeySecretProtected).HasMaxLength(1024);
            entity.Property(e => e.RazorpayLiveWebhookSecretProtected).HasMaxLength(1024);
            entity.Property(e => e.UpdatedBy).HasMaxLength(128);
            entity.HasOne(e => e.Tenant).WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TenantEmailSetting>(entity =>
        {
            entity.ToTable("tenantemailsettings");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId).IsUnique();
            entity.Property(e => e.Provider).HasMaxLength(64).HasDefaultValue("Custom").IsRequired();
            entity.Property(e => e.SmtpHost).HasMaxLength(255).IsRequired();
            entity.Property(e => e.SmtpPort).HasDefaultValue(587).IsRequired();
            entity.Property(e => e.Username).HasMaxLength(255).IsRequired();
            entity.Property(e => e.PasswordProtected).HasMaxLength(2048);
            entity.Property(e => e.FromEmail).HasMaxLength(255).IsRequired();
            entity.Property(e => e.FromName).HasMaxLength(255).IsRequired();
            entity.Property(e => e.EncryptionMode).HasMaxLength(32).HasDefaultValue("StartTls").IsRequired();
            entity.Property(e => e.IsEnabled).HasDefaultValue(true);
            entity.Property(e => e.UseRegisteredEmail).HasDefaultValue(true);
            entity.Property(e => e.IsVerified).HasDefaultValue(false);
            entity.Property(e => e.LastTestStatus).HasMaxLength(64);
            entity.Property(e => e.LastTestError).HasMaxLength(2048);
            entity.Property(e => e.UpdatedBy).HasMaxLength(128);
            entity.HasOne(e => e.Tenant).WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TenantDocumentPreference>(entity =>
        {
            entity.ToTable("tenantdocumentpreferences");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId).IsUnique();
            entity.Property(e => e.InvoiceUseProtectedDefault).HasDefaultValue(true);
            entity.Property(e => e.UpdatedBy).HasMaxLength(200);
            entity.HasOne(e => e.Tenant).WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExchangeRate>(entity =>
        {
            entity.ToTable("ExchangeRates");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.BaseCurrency).HasMaxLength(10).IsRequired();
            entity.Property(e => e.TargetCurrency).HasMaxLength(10).IsRequired();
            entity.Property(e => e.Rate).HasPrecision(18, 8).IsRequired();
            entity.Property(e => e.Provider).HasMaxLength(128).IsRequired();
            entity.HasIndex(e => new { e.TenantId, e.BaseCurrency, e.TargetCurrency }).IsUnique();
            entity.HasOne(e => e.Tenant).WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PurchaseRequest>(entity =>
        {
            entity.ToTable("PurchaseRequests");
            entity.HasKey(pr => pr.Id);
            entity.Property(pr => pr.RequestNumber).HasMaxLength(64).IsRequired();
            entity.Property(pr => pr.Status).HasConversion<int>().IsRequired();
            entity.Property(pr => pr.CustomerMessage).HasMaxLength(2000);
            entity.Property(pr => pr.TenantResponseReason).HasMaxLength(1000);
            entity.Property(pr => pr.QuotationNumberSnapshot).HasMaxLength(64);
            entity.Property(pr => pr.RowVersion).IsRowVersion();

            entity.HasIndex(pr => new { pr.TenantId, pr.RequestNumber }).IsUnique();
            entity.HasIndex(pr => new { pr.TenantId, pr.Status });
            entity.HasIndex(pr => new { pr.TenantId, pr.CustomerId, pr.CreatedAtUtc });
            entity.HasIndex(pr => new { pr.TenantId, pr.QuotationId });

            entity.HasOne(pr => pr.Tenant)
                  .WithMany()
                  .HasForeignKey(pr => pr.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pr => pr.Customer)
                  .WithMany()
                  .HasForeignKey(pr => pr.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pr => pr.RequestedByUser)
                  .WithMany()
                  .HasForeignKey(pr => pr.RequestedByUserId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pr => pr.Quotation)
                  .WithMany()
                  .HasForeignKey(pr => pr.QuotationId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasMany(pr => pr.Items)
                  .WithOne(i => i.PurchaseRequest)
                  .HasForeignKey(i => i.PurchaseRequestId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PurchaseRequestItem>(entity =>
        {
            entity.ToTable("PurchaseRequestItems");
            entity.HasKey(i => i.Id);
            entity.Property(i => i.ItemNameSnapshot).HasMaxLength(256).IsRequired();
            entity.Property(i => i.ItemType).HasMaxLength(32).HasDefaultValue("Product").IsRequired();
            entity.Property(i => i.ProductCodeSnapshot).HasMaxLength(64);
            entity.Property(i => i.UnitSnapshot).HasMaxLength(32);
            entity.Property(i => i.HsnSacSnapshot).HasMaxLength(32);
            entity.Property(i => i.TaxCategorySnapshot).HasMaxLength(64);
            entity.Property(i => i.Quantity).HasPrecision(18, 4).IsRequired();
            entity.Property(i => i.BillingPlan).HasMaxLength(32);
            entity.Property(i => i.RequestedUnitPriceSnapshot).HasPrecision(18, 2);
            entity.Property(i => i.CurrencyCode).HasMaxLength(10).HasDefaultValue("INR").IsRequired();

            entity.HasIndex(i => i.PurchaseRequestId);
            entity.HasIndex(i => new { i.TenantId, i.ProductId });

            entity.HasOne(i => i.Product)
                  .WithMany()
                  .HasForeignKey(i => i.ProductId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CustomerInvitation>(entity =>
        {
            entity.ToTable("CustomerInvitations");
            entity.HasKey(ci => ci.Id);
            entity.Property(ci => ci.CustomerName).HasMaxLength(256).IsRequired();
            entity.Property(ci => ci.Email).HasMaxLength(256).IsRequired();
            entity.Property(ci => ci.PhoneNumber).HasMaxLength(64);
            entity.Property(ci => ci.TokenHash).HasMaxLength(128).IsRequired();
            entity.Property(ci => ci.Status).HasConversion<int>().IsRequired();
            entity.Property(ci => ci.RowVersion).IsRowVersion();

            entity.HasIndex(ci => ci.TokenHash).IsUnique();
            entity.HasIndex(ci => new { ci.TenantId, ci.Email, ci.Status });
            entity.HasIndex(ci => new { ci.TenantId, ci.CreatedAtUtc });

            entity.HasOne(ci => ci.Tenant)
                  .WithMany()
                  .HasForeignKey(ci => ci.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(ci => ci.CreatedByUser)
                  .WithMany()
                  .HasForeignKey(ci => ci.CreatedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(ci => ci.AcceptedByUser)
                  .WithMany()
                  .HasForeignKey(ci => ci.AcceptedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(ci => ci.Customer)
                  .WithMany()
                  .HasForeignKey(ci => ci.CustomerId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SoftwareSubscription>(entity =>
        {
            entity.ToTable("software_subscriptions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SubscriptionCode).HasMaxLength(64).IsRequired();
            entity.Property(e => e.SubscriptionStatus).HasMaxLength(40).IsRequired();
            entity.Property(e => e.PaymentStatus).HasMaxLength(40).IsRequired();
            entity.Property(e => e.AccessStatus).HasMaxLength(40).HasDefaultValue("Inactive").IsRequired();
            entity.Property(e => e.ExternalReference).HasMaxLength(128);
            entity.Property(e => e.AccessNotes).HasMaxLength(1000);
            entity.Property(e => e.BillingCycle).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasIndex(e => new { e.TenantId, e.SubscriptionCode }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.SubscriptionStatus, e.ExpiryDateUtc });
            entity.HasIndex(e => new { e.TenantId, e.AccessStatus });
            entity.HasIndex(e => new { e.TenantId, e.InvoiceId });
            entity.HasIndex(e => new { e.TenantId, e.LatestInvoiceId });

            entity.HasOne(e => e.Tenant)
                  .WithMany()
                  .HasForeignKey(e => e.TenantId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Product)
                  .WithMany()
                  .HasForeignKey(e => e.ProductId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Invoice)
                  .WithMany()
                  .HasForeignKey(e => e.InvoiceId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(e => e.LatestInvoice)
                  .WithMany()
                  .HasForeignKey(e => e.LatestInvoiceId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SubscriptionHistory>(entity =>
        {
            entity.ToTable("subscription_histories");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Action).HasMaxLength(64).IsRequired();
            entity.Property(e => e.PreviousStatus).HasMaxLength(40);
            entity.Property(e => e.NewStatus).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.PerformedBy).HasMaxLength(200);
            entity.HasIndex(e => new { e.TenantId, e.SubscriptionId, e.CreatedAtUtc });

            entity.HasOne(e => e.Subscription)
                  .WithMany(s => s.History)
                  .HasForeignKey(e => e.SubscriptionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SubscriptionReminderSetting>(entity =>
        {
            entity.ToTable("subscription_reminder_settings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ReminderDaysCsv).HasMaxLength(100).IsRequired();
            entity.Property(e => e.ContactEmail).HasMaxLength(255);
            entity.Property(e => e.ContactPhone).HasMaxLength(50);
            entity.Property(e => e.RenewalInstructions).HasMaxLength(2000);
            entity.Property(e => e.UpdatedBy).HasMaxLength(200);
            entity.HasIndex(e => e.TenantId).IsUnique();
        });

        modelBuilder.Entity<SubscriptionTriggerEvent>(entity =>
        {
            entity.ToTable("subscription_trigger_events");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EventId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.IdempotencyKey).HasMaxLength(255).IsRequired();
            entity.Property(e => e.EventType).HasMaxLength(80).IsRequired();
            entity.Property(e => e.SoftwareProductName).HasMaxLength(255).IsRequired();
            entity.Property(e => e.SubscriptionStatus).HasMaxLength(40).IsRequired();
            entity.Property(e => e.PaymentStatus).HasMaxLength(40).IsRequired();
            entity.Property(e => e.DeliveryStatus).HasMaxLength(40).IsRequired();
            entity.Property(e => e.EmailDeliveryStatus).HasMaxLength(40).IsRequired();
            entity.Property(e => e.LockedByInstance).HasMaxLength(128);
            entity.Property(e => e.LastError).HasMaxLength(1000);
            entity.Property(e => e.PayloadJson).HasColumnType("longtext").IsRequired();
            entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.SubscriptionId, e.EventDateUtc });
            entity.HasIndex(e => new { e.DeliveryStatus, e.NextRetryAtUtc, e.LockedUntilUtc });

            entity.HasOne(e => e.Subscription)
                  .WithMany(s => s.TriggerEvents)
                  .HasForeignKey(e => e.SubscriptionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });



        var dateTimeConverter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
            v => v,
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        var nullableDateTimeConverter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?>(
            v => v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime))
                {
                    property.SetValueConverter(dateTimeConverter);
                }
                else if (property.ClrType == typeof(DateTime?))
                {
                    property.SetValueConverter(nullableDateTimeConverter);
                }
            }
        }
    }
}

