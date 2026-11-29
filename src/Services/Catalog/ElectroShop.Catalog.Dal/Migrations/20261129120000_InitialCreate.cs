using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ElectroShop.Catalog.Dal.Migrations;

/// <summary>
/// Початкова міграція: створює схему cat з усіма таблицями, ключами,
/// індексами, CHECK-обмеженнями та статичними довідковими даними (HasData).
/// Згенерувати заново: dotnet ef migrations add InitialCreate
///   --project src/ElectroShop.Catalog.Dal --startup-project src/ElectroShop.Catalog.Api
/// </summary>
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "cat");

        migrationBuilder.CreateTable(
            name: "Brands",
            schema: "cat",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Country = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Brands", x => x.Id));

        migrationBuilder.CreateTable(
            name: "Categories",
            schema: "cat",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Slug = table.Column<string>(type: "nvarchar(140)", maxLength: 140, nullable: false),
                ParentCategoryId = table.Column<int>(type: "int", nullable: true),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
                table.CheckConstraint("CK_Categories_NotSelfParent", "[ParentCategoryId] IS NULL OR [ParentCategoryId] <> [Id]");
                table.ForeignKey(
                    name: "FK_Categories_Categories_ParentCategoryId",
                    column: x => x.ParentCategoryId,
                    principalSchema: "cat",
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Products",
            schema: "cat",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Sku = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                StockQuantity = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                BrandId = table.Column<int>(type: "int", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                AverageRating = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: true),
                ReviewsCount = table.Column<int>(type: "int", nullable: false),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                RowVer = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Products", x => x.Id);
                table.CheckConstraint("CK_Products_Price", "[Price] > 0");
                table.CheckConstraint("CK_Products_Stock", "[StockQuantity] >= 0");
                table.CheckConstraint("CK_Products_Rating", "[AverageRating] IS NULL OR ([AverageRating] >= 1 AND [AverageRating] <= 5)");
                table.ForeignKey(
                    name: "FK_Products_Brands_BrandId",
                    column: x => x.BrandId,
                    principalSchema: "cat",
                    principalTable: "Brands",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ProductDetails",
            schema: "cat",
            columns: table => new
            {
                ProductId = table.Column<long>(type: "bigint", nullable: false),
                Description = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                WeightGrams = table.Column<int>(type: "int", nullable: true),
                WarrantyMonths = table.Column<byte>(type: "tinyint", nullable: false, defaultValue: (byte)12),
                SpecsJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProductDetails", x => x.ProductId);     // PK = FK → 1:1
                table.CheckConstraint("CK_ProductDetails_Weight", "[WeightGrams] IS NULL OR [WeightGrams] > 0");
                table.CheckConstraint("CK_ProductDetails_Specs", "[SpecsJson] IS NULL OR ISJSON([SpecsJson]) = 1");
                table.ForeignKey(
                    name: "FK_ProductDetails_Products_ProductId",
                    column: x => x.ProductId,
                    principalSchema: "cat",
                    principalTable: "Products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ProductImages",
            schema: "cat",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ProductId = table.Column<long>(type: "bigint", nullable: false),
                Url = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                Alt = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                SortOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                IsPrimary = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProductImages", x => x.Id);
                table.ForeignKey(
                    name: "FK_ProductImages_Products_ProductId",
                    column: x => x.ProductId,
                    principalSchema: "cat",
                    principalTable: "Products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ProductCategories",
            schema: "cat",
            columns: table => new
            {
                ProductId = table.Column<long>(type: "bigint", nullable: false),
                CategoryId = table.Column<int>(type: "int", nullable: false),
                AddedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                AddedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, defaultValue: "system"),
                IsPrimary = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                SortOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
            },
            constraints: table =>
            {
                // складений ключ проміжної сутності M:N
                table.PrimaryKey("PK_ProductCategories", x => new { x.ProductId, x.CategoryId });
                table.ForeignKey(
                    name: "FK_ProductCategories_Products_ProductId",
                    column: x => x.ProductId,
                    principalSchema: "cat",
                    principalTable: "Products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ProductCategories_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalSchema: "cat",
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        // --- статичні довідкові дані (HasData) ---
        migrationBuilder.InsertData(
            schema: "cat",
            table: "Brands",
            columns: new[] { "Id", "Name", "Country", "IsDeleted", "CreatedAt" },
            values: new object[,]
            {
                { 1, "Lenta", "Україна", false, new DateTime(2026, 1, 1) },
                { 2, "Nordic", "Польща", false, new DateTime(2026, 1, 1) },
                { 3, "Kinex", "Чехія", false, new DateTime(2026, 1, 1) }
            });

        migrationBuilder.InsertData(
            schema: "cat",
            table: "Categories",
            columns: new[] { "Id", "Name", "Slug", "ParentCategoryId", "IsDeleted", "CreatedAt" },
            values: new object[,]
            {
                { 1, "Комп'ютерна техніка", "computers", null, false, new DateTime(2026, 1, 1) },
                { 2, "Аудіо", "audio", null, false, new DateTime(2026, 1, 1) },
                { 3, "Аксесуари", "accessories", null, false, new DateTime(2026, 1, 1) },
                { 4, "Ноутбуки", "laptops", 1, false, new DateTime(2026, 1, 1) },
                { 5, "Монітори", "monitors", 1, false, new DateTime(2026, 1, 1) },
                { 6, "Смартфони", "phones", 1, false, new DateTime(2026, 1, 1) },
                { 7, "Навушники", "headphones", 2, false, new DateTime(2026, 1, 1) },
                { 8, "Клавіатури", "keyboards", 3, false, new DateTime(2026, 1, 1) },
                { 9, "Накопичувачі", "storage", 3, false, new DateTime(2026, 1, 1) }
            });

        // --- індекси ---
        migrationBuilder.CreateIndex(
            name: "UX_Brands_Name", schema: "cat", table: "Brands", column: "Name", unique: true);

        migrationBuilder.CreateIndex(
            name: "UX_Categories_Slug_Alive", schema: "cat", table: "Categories", column: "Slug",
            unique: true, filter: "[IsDeleted] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_Parent", schema: "cat", table: "Categories", column: "ParentCategoryId");

        migrationBuilder.CreateIndex(
            name: "UX_Products_Sku_Alive", schema: "cat", table: "Products", column: "Sku",
            unique: true, filter: "[IsDeleted] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_Products_Brand_Price", schema: "cat", table: "Products",
            columns: new[] { "BrandId", "Price" },
            filter: "[IsDeleted] = 0 AND [IsActive] = 1")
            .Annotation("SqlServer:Include", new[] { "Name", "Sku", "StockQuantity" });

        migrationBuilder.CreateIndex(
            name: "IX_Products_Name", schema: "cat", table: "Products", column: "Name");

        migrationBuilder.CreateIndex(
            name: "UX_ProductImages_Url", schema: "cat", table: "ProductImages",
            columns: new[] { "ProductId", "Url" }, unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ProductImages_Product_Sort", schema: "cat", table: "ProductImages",
            columns: new[] { "ProductId", "SortOrder" })
            .Annotation("SqlServer:Include", new[] { "Url", "Alt" });

        migrationBuilder.CreateIndex(
            name: "UX_ProductImages_OnePrimary", schema: "cat", table: "ProductImages",
            column: "ProductId", unique: true, filter: "[IsPrimary] = 1");

        migrationBuilder.CreateIndex(
            name: "IX_PC_Category_Sort", schema: "cat", table: "ProductCategories",
            columns: new[] { "CategoryId", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "UX_PC_OnePrimary", schema: "cat", table: "ProductCategories",
            column: "ProductId", unique: true, filter: "[IsPrimary] = 1");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ProductCategories", schema: "cat");
        migrationBuilder.DropTable(name: "ProductDetails", schema: "cat");
        migrationBuilder.DropTable(name: "ProductImages", schema: "cat");
        migrationBuilder.DropTable(name: "Products", schema: "cat");
        migrationBuilder.DropTable(name: "Categories", schema: "cat");
        migrationBuilder.DropTable(name: "Brands", schema: "cat");
    }
}
