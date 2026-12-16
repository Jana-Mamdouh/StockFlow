# تشغيل StockFlow على Mac

## تجربة الواجهة مباشرة
النسخة المستقلة StockFlow-Demo.html (مرفقة منفصلة من نفس Angular Build) تفتح بالضغط عليها مرتين أو فتحها في Chrome. البيانات تجريبية ومحلية فقط. لا تحتاج Docker أو Node.

## تشغيل المشروع الحقيقي
1. نزلي Docker Desktop وافتحيه.
2. فكي ضغط المشروع وافتحي Terminal داخل فولدر StockFlow.
3. نفذي:
   ```bash
   cp .env.example .env
   open -e .env
   ```
4. غيّري كلمات السر وقيمة JWT_KEY في الملف لقيم قوية خاصة بيكي. احفظي الملف.
5. نفذي:
   ```bash
   docker compose up --build
   ```
6. افتحي http://localhost:4200 وسجلي دخول بالـ ADMIN_EMAIL وADMIN_PASSWORD من .env.
7. أضيفي منتجًا، استلمي كمية من المخزون، ثم احجزي طلبًا واذهبي لصفحة Orders لتأكيده أو إلغائه.
8. Swagger على http://localhost:8080/swagger والبريد المحلي على http://localhost:8025.

ملاحظة: SQL Server يعمل بصورة Linux amd64؛ في Apple Silicon قد يلزم تفعيل المحاكاة أو استخدام SQL Server على جهاز/سيرفر منفصل. لو عندك Database قديمة من النسخة الأولى، احتفظي بنسخة احتياطية واستخدمي قاعدة جديدة للمهاجرات، ولا تمسحي بياناتك.

## رفعه على GitHub
- Repository name: StockFlow
- Description: Full-stack inventory and order management with ASP.NET Core, Angular, SQL Server, concurrency-safe reservations, JWT and Docker.
- ارفعي محتويات فولدر StockFlow شامل الملفات المخفية .github و.gitignore، من غير .env أو node_modules أو bin أو obj أو dist.
- في Settings > Pages اختاري GitHub Actions.
- في Actions اختاري Deploy StockFlow Demo to GitHub Pages ثم Run workflow.
- بعد نجاح النشر استخدمي رابط الـ Pages المعروض. الـ Demo هو نسخة Frontend فقط؛ تشغيل SQL Server و.NET API يتطلب استضافة منفصلة.
