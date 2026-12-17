# PRC-402 — تخزين طلب الشراء وحماية بياناته

**التذكرة:** Procurement persistence: schema `procurement`، migrations وRLS.

**المصدر:** [Backend ticket list](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة PRC-402](https://app.notion.com/p/42831d3737798100b62ef86313b781ff) · [06 Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)
**الحالة في الكود الحالي:** تخزين طلب الشراء وبنوده موجود في PostgreSQL مع RLS وقيود tenant.

## نطاق التذكرة

نقل بيانات الـPurchase Request من منطق الـdomain إلى persistence حقيقية، وعزل الجداول في schema خاصة بالموديول، مع منع tenant من الوصول لصفوف tenant آخر.

## ما ينفذه الكود

- [ProcurementDbContext.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Persistence/ProcurementDbContext.cs) يضبط schema باسم `procurement` ويعرّف جداول الموديول.
- [PurchaseRequestConfiguration.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Persistence/Configurations/PurchaseRequestConfiguration.cs) وتهيئة البنود تربطان الـaggregate بجدولي `purchase_requests` و`purchase_request_lines`.
- الـmigration الأساسية `20261129235414_InitialPurchaseRequestPersistence` تنشئ الجداول والفهارس والقيود. علاقة البند بالأب تستخدم `tenant_id` ضمن المفتاح حتى لا يرتبط بند بطلب في tenant آخر.
- سياسات Row-Level Security مفعّلة على جداول الطلب والبنود باستخدام tenant الحالي، وبيتم تسجيل migration مع Procurement module.
- لا يوجد mock لقاعدة البيانات في مسار التطبيق؛ التسجيل يستخدم EF Core وNpgsql.

## API وSwagger

PRC-402 تذكرة تخزين فقط؛ لا تضيف endpoint. الـendpoints الموجودة لطلبات الشراء موثقة في تقرير PRC-403.

## الاختبارات والتحقق

- [ProcurementModelTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/ProcurementModelTests.cs) يفحص تطابق EF model مع migration snapshot ويولد SQL للـmigrations ويفحص تضمين RLS على الجداول الجديدة.
- آخر نتيجة مسجلة لاختبارات Procurement Domain في مراجعة الكود: **93 ناجحًا، 0 فاشل**؛ لم أعد تشغيلها أثناء كتابة التقرير.
- فحص SQL المولد ووجود RLS لا يساوي اختبار PostgreSQL حيًّا يثبت عزل tenant A عن tenant B. لم أجد اختبارًا تكامليًا مخصصًا لهذا السيناريو ضمن مجموعة Procurement الحالية.

## ما يظل خارج التذكرة

- PRC-402 يغطي الكيانات الموجودة وقتها: الطلب وبنوده. كيانات مثل `budget_checks` وحقول/علاقات أوسع في مواصفة Procurement ليست جزءًا من هذه migration الأساسية.
- إضافة جدول أو سياسة RLS لكيان جديد تقع مع التذكرة التي تضيف ذلك الكيان؛ migrations لاحقة أضافت جداول أخرى للموديول.
- تنفيذ migration على قاعدة تشغيلية والتحقق من عزل tenants فعليًا يحتاجان بيئة PostgreSQL واختبار تكامل.

## ملفات مرجعية

- [ProcurementDbContext.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Persistence/ProcurementDbContext.cs)
- [PurchaseRequestConfiguration.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Persistence/Configurations/PurchaseRequestConfiguration.cs)
- [ProcurementModelTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/ProcurementModelTests.cs)
