using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Dokoon.Modules.Finance.Infrastructure.Migrations;

[DbContext(typeof(FinanceDbContext))]
internal sealed class FinanceDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => BuildInitialModel(modelBuilder);

    internal static void BuildInitialModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("finance").HasAnnotation("ProductVersion", "10.0.15")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.HasPostgresExtension(modelBuilder, "postgis");
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("Dokoon.Modules.Finance.Domain.FrozenRestaurantStatement", entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedNever().HasColumnType("uuid").HasColumnName("id");
            entity.Property<Guid>("RestaurantId").HasColumnType("uuid").HasColumnName("restaurant_id");
            entity.Property<Guid>("CityId").HasColumnType("uuid").HasColumnName("city_id");
            entity.Property<string>("Name").IsRequired().HasMaxLength(80).HasColumnType("character varying(80)").HasColumnName("name");
            entity.Property<DateTimeOffset>("FrozenAt").HasColumnType("timestamp with time zone").HasColumnName("frozen_at");
            entity.Property<Guid>("FrozenBy").HasColumnType("uuid").HasColumnName("frozen_by");
            entity.Property<string>("FreezeReason").IsRequired().HasMaxLength(500).HasColumnType("character varying(500)").HasColumnName("freeze_reason");
            entity.Property<int>("OrderCount").HasColumnType("integer").HasColumnName("order_count");
            entity.Property<long>("GrossTotal").HasColumnType("bigint").HasColumnName("gross_total");
            entity.Property<decimal>("CommissionRate").HasPrecision(5, 2).HasColumnType("numeric(5,2)").HasColumnName("commission_rate");
            entity.Property<long>("Commission").HasColumnType("bigint").HasColumnName("commission");
            entity.Property<long>("OnlineSales").HasColumnType("bigint").HasColumnName("online_sales");
            entity.Property<long>("CashSales").HasColumnType("bigint").HasColumnName("cash_sales");
            entity.Property<long>("CourierFees").HasColumnType("bigint").HasColumnName("courier_fees");
            entity.Property<long>("RestaurantCash").HasColumnType("bigint").HasColumnName("restaurant_cash");
            entity.Property<long>("DebtCarriedIn").HasColumnType("bigint").HasColumnName("debt_carried_in");
            entity.Property<long>("Net").HasColumnType("bigint").HasColumnName("net");
            entity.Property<DateTimeOffset?>("PaidAt").HasColumnType("timestamp with time zone").HasColumnName("paid_at");
            entity.Property<Guid?>("PaidBy").HasColumnType("uuid").HasColumnName("paid_by");
            entity.Property<string?>("PayoutReason").HasMaxLength(500).HasColumnType("character varying(500)").HasColumnName("payout_reason");
            entity.HasKey("Id");
            entity.HasIndex("CityId", "FrozenAt");
            entity.HasIndex("RestaurantId", "CityId", "FrozenAt");
            entity.ToTable("restaurant_statements", "finance");
        });

        modelBuilder.Entity("Dokoon.Modules.Finance.Infrastructure.StatementOrder", entity =>
        {
            entity.Property<Guid>("OrderId").ValueGeneratedNever().HasColumnType("uuid").HasColumnName("order_id");
            entity.Property<Guid>("StatementId").HasColumnType("uuid").HasColumnName("statement_id");
            entity.HasKey("OrderId");
            entity.HasIndex("StatementId");
            entity.ToTable("statement_orders", "finance");
            entity.HasOne("Dokoon.Modules.Finance.Domain.FrozenRestaurantStatement", null).WithMany()
                .HasForeignKey("StatementId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
    }
}
