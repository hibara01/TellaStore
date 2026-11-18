-- P2 (D3) — فهارس pg_trgm GIN لتسريع البحث النصي (Contains) على Product.Name/Description.
-- هذا السكربت يدوي (لا يُولّد تلقائيًا من EF Core) لأنه يتطلب إضافة امتداد pg_trgm.
-- يشغّله المالك على قاعدة بيانات PostgreSQL بعد إنشاء الـ migrations النهائية.
--
-- التأثير: يحوّل بحث Name.Contains / Description.Contains من Full Table Scan
-- إلى فهرسة trigram (fuzzy search سريع).
--
-- التشغيل:
--   psql -d tellastore -f Scripts/add_pg_trgm_indexes.sql

-- 1) تفعيل امتداد pg_trgm (يتطلب صلاحية SUPERUSER أو دور مُدارة الامتدادات على بعض المزودين)
CREATE EXTENSION IF NOT EXISTS pg_trgm;

-- 2) فهارس GIN لتسريع البحث بـ LIKE/Contains على النصوص العربية والإنجليزية
CREATE INDEX IF NOT EXISTS "IX_Products_Name_trgm"
    ON "Products" USING GIN ("Name" gin_trgm_ops);

CREATE INDEX IF NOT EXISTS "IX_Products_Description_trgm"
    ON "Products" USING GIN ("Description" gin_trgm_ops);

-- ملاحظة: فهارس b-tree على BasePrice/CachedAverageRating/Color/Size أُضيفت عبر
-- EF Core (ApplicationDbContext.OnModelCreating) وستُولّد في الـ migration القادم.
