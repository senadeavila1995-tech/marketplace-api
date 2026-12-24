using Microsoft.EntityFrameworkCore;
using Marketplace.API.Models;

namespace Marketplace.API.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<SellerPaymentAccount> SellerPaymentAccounts => Set<SellerPaymentAccount>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<PromotionNotification> PromotionNotifications => Set<PromotionNotification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // USERS
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");

            entity.Property(e => e.Name)
                .HasColumnName("name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(e => e.Email)
                .HasColumnName("email")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(e => e.PasswordHash)
                .HasColumnName("password_hash")
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(e => e.Role)
                .HasColumnName("role")
                .HasColumnType("enum('ADMIN','SELLER','CUSTOMER')")
                .HasDefaultValue("CUSTOMER")
                .IsRequired();

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp")
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.Property(e => e.GoogleId)
                .HasColumnName("google_id")
                .HasMaxLength(255);

            entity.Property(e => e.AuthProvider)
                .HasColumnName("auth_provider")
                .HasMaxLength(20)
                .HasDefaultValue("LOCAL")
                .IsRequired();

            entity.Property(e => e.PromotionsAuthorized)
                .HasColumnName("promotions_authorized")
                .HasDefaultValue(false);

            entity.Property(e => e.PromotionsAuthorizedAt)
                .HasColumnName("promotions_authorized_at");

            entity.Property(e => e.TermsAccepted)
                .HasColumnName("terms_accepted")
                .HasDefaultValue(false);

            entity.Property(e => e.TermsAcceptedAt)
                .HasColumnName("terms_accepted_at");

            entity.HasIndex(e => e.Email).IsUnique();
            entity.HasIndex(e => e.GoogleId).IsUnique();
        });

        // ORDERS
        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.Property(e => e.Total)
                .HasColumnName("total")
                .HasPrecision(10, 2);

            entity.Property(e => e.Status)
                .HasColumnName("status")
                .HasColumnType("enum('PENDING','PAID','SHIPPED','DELIVERED','CANCELLED')")
                .HasDefaultValue("PENDING")
                .IsRequired();

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp")
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(o => o.User)
                .WithMany()
                .HasForeignKey(o => o.UserId);
        });

        // ORDER ITEMS
        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.ToTable("order_items");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.OrderId).HasColumnName("order_id");
            entity.Property(e => e.ProductId).HasColumnName("product_id");
            entity.Property(e => e.Quantity).HasColumnName("quantity");

            entity.Property(e => e.Price)
                .HasColumnName("price")
                .HasPrecision(10, 2);

            entity.Property(e => e.Status)
                .HasColumnName("status")
                .HasMaxLength(20)
                .HasDefaultValue("PENDING")
                .IsRequired();

            entity.HasOne(oi => oi.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(oi => oi.OrderId);

            entity.HasOne(oi => oi.Product)
                .WithMany()
                .HasForeignKey(oi => oi.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // PAYMENTS
        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.OrderId).HasColumnName("order_id");

            entity.Property(e => e.Method)
                .HasColumnName("method")
                .HasMaxLength(50)
                .HasDefaultValue("SIMULATED")
                .IsRequired();

            entity.Property(e => e.Status)
                .HasColumnName("status")
                .HasColumnType("enum('PENDING','COMPLETED','FAILED')")
                .HasDefaultValue("PENDING")
                .IsRequired();

            entity.Property(e => e.PaidAt)
                .HasColumnName("paid_at")
                .HasColumnType("timestamp");

            entity.Property(e => e.SellerId).HasColumnName("seller_id");
            entity.Property(e => e.StoreId).HasColumnName("store_id");

            entity.Property(e => e.ReleaseDate)
                .HasColumnName("release_date")
                .HasColumnType("datetime");

            entity.Property(e => e.AdminConfirmed)
                .HasColumnName("admin_confirmed")
                .HasDefaultValue(false);

            entity.Property(e => e.EscrowStatus)
                .HasColumnName("escrow_status")
                .HasColumnType("enum('HELD','READY','RELEASED')")
                .HasDefaultValue("HELD")
                .IsRequired();

            entity.HasOne(p => p.Order)
                .WithMany()
                .HasForeignKey(p => p.OrderId);
        });

        // SELLER PAYMENT ACCOUNTS
        modelBuilder.Entity<SellerPaymentAccount>(entity =>
        {
            entity.ToTable("seller_payment_accounts");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.StoreId).HasColumnName("store_id");

            entity.Property(e => e.Provider)
                .HasColumnName("provider")
                .HasColumnType("enum('PAYPAL')")
                .HasDefaultValue("PAYPAL")
                .IsRequired();

            entity.Property(e => e.PaypalEmail)
                .HasColumnName("paypal_email")
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(e => e.IsVerified)
                .HasColumnName("is_verified")
                .HasDefaultValue(false);

            entity.Property(e => e.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(false);

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp")
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Store)
                .WithMany()
                .HasForeignKey(x => x.StoreId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // STORES
        modelBuilder.Entity<Store>(entity =>
        {
            entity.ToTable("stores");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");

            entity.Property(e => e.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(e => e.Description)
                .HasColumnName("description")
                .HasColumnType("text");

            entity.Property(e => e.UserId).HasColumnName("user_id");

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp")
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId);
        });

        // PRODUCTS
        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("products");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.StoreId).HasColumnName("store_id");
            entity.Property(e => e.CategoryId).HasColumnName("category_id");

            entity.Property(e => e.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(e => e.Description)
                .HasColumnName("description")
                .HasColumnType("text")
                .IsRequired();

            entity.Property(e => e.Price)
                .HasColumnName("price")
                .HasPrecision(10, 2);

            entity.Property(e => e.Stock)
                .HasColumnName("stock")
                .HasDefaultValue(0);

            entity.Property(e => e.ImageUrl)
                .HasColumnName("image_url")
                .HasMaxLength(255);

            entity.Property(e => e.Status)
                .HasColumnName("status")
                .HasDefaultValue(true);

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp")
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(p => p.Store)
                .WithMany(s => s.Products)
                .HasForeignKey(p => p.StoreId);

            entity.HasOne(p => p.Category)
                .WithMany()
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // PROMOTIONS
        modelBuilder.Entity<Promotion>(entity =>
        {
            entity.ToTable("promotions");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.ProductId).HasColumnName("product_id");

            entity.Property(e => e.Title)
                .HasColumnName("title")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(e => e.Description)
                .HasColumnName("description")
                .HasColumnType("text");

            entity.Property(e => e.StartsAt)
                .HasColumnName("starts_at")
                .HasColumnType("datetime");

            entity.Property(e => e.EndsAt)
                .HasColumnName("ends_at")
                .HasColumnType("datetime");

            entity.Property(e => e.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(true);

            entity.Property(e => e.IsFeatured)
                .HasColumnName("is_featured")
                .HasDefaultValue(false);

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("datetime");

            entity.HasOne(p => p.Product)
                .WithMany()
                .HasForeignKey(p => p.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // PUSH SUBSCRIPTIONS
        modelBuilder.Entity<PushSubscription>(entity =>
        {
            entity.ToTable("push_subscriptions");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");

            entity.Property(e => e.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(e => e.Endpoint)
                .HasColumnName("endpoint")
                .HasColumnType("text")
                .IsRequired();

            entity.Property(e => e.EndpointHash)
                .HasColumnName("endpoint_hash")
                .HasColumnType("char(64)")
                .HasMaxLength(64)
                .IsRequired();

            entity.HasIndex(e => e.EndpointHash)
                .IsUnique()
                .HasDatabaseName("uq_push_subscriptions_endpoint_hash");

            entity.Property(e => e.P256dh)
                .HasColumnName("p256dh")
                .HasColumnType("text")
                .IsRequired();

            entity.Property(e => e.Auth)
                .HasColumnName("auth")
                .HasColumnType("text")
                .IsRequired();

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("datetime")
                .IsRequired();

            entity.Property(e => e.LastSeenAt)
                .HasColumnName("last_seen_at")
                .HasColumnType("datetime");

            entity.Property(e => e.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(true);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // PROMOTION NOTIFICATIONS
        modelBuilder.Entity<PromotionNotification>(entity =>
        {
            entity.ToTable("promotion_notifications");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.PromotionId)
                .HasColumnName("promotion_id")
                .IsRequired();

            entity.Property(e => e.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(e => e.SentAt)
                .HasColumnName("sent_at")
                .HasColumnType("datetime")
                .IsRequired();

            entity.HasIndex(e => new
            {
                e.PromotionId,
                e.UserId
            }).IsUnique();

            entity.HasOne(e => e.Promotion)
                .WithMany()
                .HasForeignKey(e => e.PromotionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // CATEGORIES
        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("categories");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id).HasColumnName("id");

            entity.Property(e => e.Name)
                .HasColumnName("name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp")
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
        });
    }
}
