-- ============================================================================
--  Clothique AI — optional read-only database layer
--  See docs/AI-Database-Access-Policy.md §6.2
--
--  The app itself only runs aggregate EF Core queries. These views + a dedicated
--  login are defence-in-depth for any future raw-SQL / NL→SQL feature.
--
--  Run once on ClothShowroomDB, then point ConnectionStrings:AiReadOnly at the
--  new login. Nothing here is used by the current app.
-- ============================================================================

USE ClothShowroomDB;
GO

IF SCHEMA_ID(N'ai') IS NULL EXEC(N'CREATE SCHEMA ai AUTHORIZATION dbo;');
GO

-- ── Customers / orders (no identity columns) ────────────────────────────────
CREATE OR ALTER VIEW ai.vw_OrderSummary
AS
SELECT
    o.Id                AS OrderId,
    o.OrderNumber,
    CAST(DATEADD(HOUR, 6, o.CreatedAt) AS date) AS OrderDateLocal,
    o.Channel,
    o.Status,
    o.TotalAmount,
    ISNULL(p.PaidAmount, 0)                    AS PaidAmount,
    o.TotalAmount - ISNULL(p.PaidAmount, 0)    AS DueAmount,
    o.City,
    o.Area
FROM dbo.Orders o
OUTER APPLY (
    SELECT SUM(pm.Amount) AS PaidAmount
    FROM dbo.Payments pm
    WHERE pm.OrderId = o.Id
) p;
GO

-- ── Daily sales by channel ───────────────────────────────────────────────────
CREATE OR ALTER VIEW ai.vw_SalesDaily
AS
SELECT
    CAST(DATEADD(HOUR, 6, o.CreatedAt) AS date) AS SaleDateLocal,
    o.Channel,
    COUNT(*)                                             AS Orders,
    SUM(CASE WHEN o.Status = 6 THEN 1 ELSE 0 END)        AS CancelledOrders,
    SUM(CASE WHEN o.Status = 6 THEN 0 ELSE o.TotalAmount END) AS Revenue
FROM dbo.Orders o
GROUP BY CAST(DATEADD(HOUR, 6, o.CreatedAt) AS date), o.Channel;
GO

-- ── Product / variant performance with purchase cost (COGS inputs) ─────────
CREATE OR ALTER VIEW ai.vw_ProductPerformance
AS
SELECT
    p.Id                        AS ProductId,
    p.Name                      AS ProductName,
    p.Brand,
    p.Fabric,
    v.Id                        AS VariantId,
    v.Sku,
    v.Size,
    v.Color,
    v.Price                     AS SellingPrice,
    v.StockQuantity,
    v.LowStockThreshold,
    ISNULL(bp.PurchasedQty, 0)  AS PurchasedQty,
    ISNULL(bp.PurchaseCost, 0)  AS PurchaseCost,
    CAST(CASE WHEN ISNULL(bp.PurchasedQty, 0) > 0
              THEN ISNULL(bp.PurchaseCost, 0) / bp.PurchasedQty
              ELSE 0 END AS decimal(18, 2)) AS AverageCost,
    ISNULL(s.SoldQty, 0)        AS SoldQty,
    ISNULL(s.SoldRevenue, 0)    AS SoldRevenue
FROM dbo.ProductVariants v
JOIN dbo.Products p ON p.Id = v.ProductId
OUTER APPLY (
    SELECT SUM(pi.Quantity) AS PurchasedQty,
           SUM(pi.Quantity * pi.UnitCost) AS PurchaseCost
    FROM dbo.PurchaseItems pi
    WHERE pi.ProductVariantId = v.Id
) bp
OUTER APPLY (
    SELECT SUM(oi.Quantity) AS SoldQty,
           SUM(oi.Quantity * oi.UnitPrice) AS SoldRevenue
    FROM dbo.OrderItems oi
    JOIN dbo.Orders o ON o.Id = oi.OrderId
    WHERE oi.ProductVariantId = v.Id AND o.Status <> 6
) s;
GO

-- ── Stock snapshot ──────────────────────────────────────────────────────────
CREATE OR ALTER VIEW ai.vw_StockSnapshot
AS
SELECT
    ProductName, Brand, Fabric, VariantId, Sku, Size, Color,
    StockQuantity, LowStockThreshold, SellingPrice, AverageCost,
    CAST(StockQuantity * AverageCost AS decimal(18, 2)) AS StockValue,
    CAST(StockQuantity * SellingPrice AS decimal(18, 2)) AS RetailValue,
    CASE WHEN StockQuantity <= 0 THEN 'Out'
         WHEN StockQuantity <= LowStockThreshold THEN 'Low'
         ELSE 'Ok' END AS StockState
FROM ai.vw_ProductPerformance;
GO

-- ── Payment mix by day and method (no reference / TrxID) ───────────────────
CREATE OR ALTER VIEW ai.vw_PaymentMix
AS
SELECT
    CAST(DATEADD(HOUR, 6, pm.PaidAt) AS date) AS PaidDateLocal,
    pm.Method,
    COUNT(*)        AS Payments,
    SUM(pm.Amount)  AS Amount
FROM dbo.Payments pm
GROUP BY CAST(DATEADD(HOUR, 6, pm.PaidAt) AS date), pm.Method;
GO

-- ── Search demand ───────────────────────────────────────────────────────────
CREATE OR ALTER VIEW ai.vw_SearchTrends
AS
SELECT
    CAST(DATEADD(HOUR, 6, sl.CreatedAt) AS date) AS SearchDateLocal,
    LTRIM(RTRIM(sl.Term))                        AS Term,
    COUNT(*)                                     AS Searches,
    SUM(CASE WHEN sl.ResultCount <= 0 THEN 1 ELSE 0 END) AS ZeroResults,
    CAST(AVG(CAST(sl.ResultCount AS decimal(10, 2))) AS decimal(10, 2)) AS AverageResults,
    SUM(CASE WHEN sl.WasFuzzy = 1 THEN 1 ELSE 0 END) AS FuzzySearches
FROM dbo.SearchLogs sl
WHERE LEN(LTRIM(RTRIM(sl.Term))) > 0
GROUP BY CAST(DATEADD(HOUR, 6, sl.CreatedAt) AS date), LTRIM(RTRIM(sl.Term));
GO

-- ── Cart conversion ─────────────────────────────────────────────────────────
CREATE OR ALTER VIEW ai.vw_ConversionDaily
AS
SELECT
    CAST(DATEADD(HOUR, 6, cs.CreatedAt) AS date) AS DayLocal,
    COUNT(*) AS Carts,
    SUM(CASE WHEN cs.Status = 1 THEN 1 ELSE 0 END) AS ConvertedCarts,
    CAST(CASE WHEN COUNT(*) = 0 THEN 0
              ELSE 100.0 * SUM(CASE WHEN cs.Status = 1 THEN 1 ELSE 0 END) / COUNT(*)
         END AS decimal(6, 2)) AS ConversionPercent
FROM dbo.CartSnapshots cs
GROUP BY CAST(DATEADD(HOUR, 6, cs.CreatedAt) AS date);
GO

-- ── Customer lifetime (internal id only — no name / phone / address) ───────
CREATE OR ALTER VIEW ai.vw_CustomerLifetime
AS
SELECT
    o.CustomerId,
    MIN(o.CreatedAt) AS FirstOrderAtUtc,
    MAX(o.CreatedAt) AS LastOrderAtUtc,
    COUNT(*)         AS OrderCount,
    SUM(o.TotalAmount) AS LifetimeValue
FROM dbo.Orders o
WHERE o.Status <> 6
GROUP BY o.CustomerId;
GO

-- ── Supplier spend (business names only) ───────────────────────────────────
CREATE OR ALTER VIEW ai.vw_SupplierPurchaseSummary
AS
SELECT
    s.Id            AS SupplierId,
    s.Name          AS SupplierName,
    COUNT(DISTINCT pu.Id) AS PurchaseCount,
    ISNULL(SUM(pu.TotalAmount), 0) AS TotalPurchased,
    ISNULL(SUM(sp.Amount), 0)      AS TotalPaid
FROM dbo.Suppliers s
LEFT JOIN dbo.Purchases pu ON pu.SupplierId = s.Id
LEFT JOIN dbo.SupplierPayments sp ON sp.PurchaseId = pu.Id
GROUP BY s.Id, s.Name;
GO

-- ── Staff audit activity (counts only, no old/new values) ──────────────────
CREATE OR ALTER VIEW ai.vw_AuditActivity
AS
SELECT
    CAST(DATEADD(HOUR, 6, a.Timestamp) AS date) AS DayLocal,
    a.EntityName,
    a.Action,
    COUNT(*) AS Entries
FROM dbo.AuditLogs a
GROUP BY CAST(DATEADD(HOUR, 6, a.Timestamp) AS date), a.EntityName, a.Action;
GO

-- ============================================================================
--  Dedicated read-only login — uncomment and replace the password.
--  Ownership chaining lets it read ai.* views without direct dbo access.
-- ============================================================================

-- CREATE LOGIN ai_reader WITH PASSWORD = N'<REPLACE_WITH_A_STRONG_PASSWORD>',
--     CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
-- GO
-- USE ClothShowroomDB;
-- CREATE USER ai_reader FOR LOGIN ai_reader;
-- GO
-- DENY SELECT ON SCHEMA::dbo TO ai_reader;
-- GRANT SELECT ON SCHEMA::ai TO ai_reader;
-- GO

-- ============================================================================
--  Verify: should succeed
--    EXECUTE AS USER = 'ai_reader';
--    SELECT TOP (10) * FROM ai.vw_SalesDaily;
--    REVERT;
--  Verify: should fail
--    EXECUTE AS USER = 'ai_reader';
--    SELECT TOP (1) * FROM dbo.Users;
--    REVERT;
-- ============================================================================
