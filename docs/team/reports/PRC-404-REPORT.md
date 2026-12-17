# PRC-404 — استقبال Site Requests وبيانات Work Package

**التذكرة:** consumers لأحداث Planning وCore؛ طلب الموقع المؤكد يتحول لمسودة Purchase Request، وأحداث Work Package تملأ read model محليًا.

**المصدر:** [Backend ticket list](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة PRC-404](https://app.notion.com/p/42f31d373779815ab0e2cf9b1248bcee) · [06 Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)
**الحالة في الكود الحالي:** مسار event-driven موجود؛ التذكرة لا تضيف endpoint HTTP.

## نطاق التذكرة

لما Planning يؤكد طلب موقع، Procurement يستقبل الحدث وينشئ PR بحالة Draft بدل إدخال الطلب مرة ثانية. كمان يحتفظ Procurement بنسخة محلية من بيانات Work Package التي يحتاجها.

## ما ينفذه الكود

- [SiteRequestConfirmedConsumer.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/SiteRequestConfirmedConsumer.cs) يستهلك `planning.site_request.confirmed.v1`، ويتحقق من بيانات الحدث، ويبحث عن Work Package المحلي لاستخراج `ProjectId`.
- ينشئ Purchase Request مصدره `site_request`، ينسخ بيانات الطلب والبنود، ويطلب رقمًا من Platform. حالة الطلب تبدأ `Draft`.
- يحول نتيجة الميزانية القادمة من Planning إلى `BudgetReviewResult`، ويعلّم البنود المتشابهة وفق كاشف التكرار بدل رفض إنشاء الطلب.
- المستهلك idempotent، ويوجد unique index على `(tenant_id, site_request_id)` لتجنب إنشاء طلبين لنفس Site Request. معالجة الحدث وكتابة الطلب تستخدمان معاملة المستهلك.
- [WorkPackageCreatedConsumer.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/WorkPackageCreatedConsumer.cs) يعمل insert أو update لنسخة Work Package المحلية عند وصول `core.work_package.created.v1`؛ جدول القراءة tenant-scoped وعليه RLS.

## API وSwagger

لا يوجد endpoint جديد في PRC-404. الشغل خلف الكواليس عبر event consumers، وبعد استهلاك الحدث تظهر مسودة PR في قاعدة البيانات ويمكن قراءتها عبر API الطلب الموجود في PRC-403.

## الاختبارات والتحقق

- [PurchaseRequestTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/PurchaseRequestTests.cs) يختبر إنشاء طلب من Site Request وقواعد الميزانية والبيانات المرتبطة به.
- مذكرة PRC-404 تسجل تاريخيًا `Procurement.Domain.Tests` بنتيجة **21/21**، واختبارات Host بنتيجة **45/46** مع فشل metadata في Platform Imports وصفته المذكرة بأنه خارج PRC-404. هذه نتائج وقت تنفيذ التذكرة وليست إعادة تشغيل الآن.
- في مجموعة الاختبارات الحالية لم أجد اختبار تكامل مخصصًا للـconsumer مع event store وPostgreSQL؛ لا أعتبر unit test للـaggregate إثباتًا لتكامل المستهلك كاملًا.

## حدود واعتمادات

- Planning event لا يحتوي `ProjectId`، لذلك يعتمد إنشاء الطلب على وصول إسقاط Work Package من Core أولًا. إذا لم يصل بعد، يعيد المستهلك الخطأ لتتم إعادة المحاولة.
- Core ينشر حاليًا حدث الإنشاء المستخدم هنا. تحديث وأرشفة Work Package يحتاجان أحداثًا مقابلة من Core؛ لا ينفذهما هذا consumer.
- نتيجة الميزانية تُنقل من حدث Planning؛ لا يوجد في هذا المسار إعادة حساب من Cost عبر contract مستقل.
- فحص التكرار يشمل Purchase Requests الموجودة، ولا يشمل PO lines ضمن هذا النطاق.

## ملفات مرجعية

- [SiteRequestConfirmedConsumer.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/SiteRequestConfirmedConsumer.cs)
- [WorkPackageCreatedConsumer.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/WorkPackageCreatedConsumer.cs)
- [ProcurementDbContext.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Persistence/ProcurementDbContext.cs)
