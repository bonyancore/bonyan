# PRC-403 — Purchase Request API and approvals

**التذكرة:** API لإنشاء طلب الشراء وإرساله واعتماده من خلال approvals engine. تعتمد على PLT-206 للأرقام وPLT-208 للموافقات حسب قائمة التذاكر.

**المصدر:** [Backend ticket list](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [06 Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)
**الحالة في الكود الحالي:** إنشاء وقراءة وإرسال الطلب موجودة؛ الاعتماد/الرفض يصلان من حدث Platform. لا يوجد endpoint باسم approve.

## نطاق التذكرة

توفير واجهة لموظف المشتريات لإنشاء مسودة Purchase Request، قراءتها، ثم تقديمها لمحرك الموافقات. المفروض أن قرار الموافقة يغيّر حالة الطلب وفق قواعد PRC-401.

## ما ينفذه الكود

- [PurchaseRequestEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/PurchaseRequestEndpoints.cs) ينشر المسارات الثلاثة المذكورة أدناه.
- [PurchaseRequestService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/PurchaseRequestService.cs) يتحقق من المدخلات، يتأكد أن Work Packages تتبع المشروع نفسه، ويطلب رقم PR من `IProcurementPlatformGateway`.
- الإرسال يتحقق من وجود بنود ومبلغ تقديري وعملة، وينشئ طلب موافقة عبر Platform ثم يغير الطلب إلى `Submitted` داخل معاملة قاعدة بيانات واحدة.
- [ApprovalOutcomeConsumer.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/ApprovalOutcomeConsumer.cs) يستهلك نتيجة الموافقة: عند القبول يطبق قواعد الـaggregate وينشر `procurement.purchase_request.approved.v1` في outbox؛ وعند الرفض يسجل السبب.
- الوصول محمي بصلاحيات Procurement وproject access. كل مجموعة endpoints تحمل `module_code=procurement`. أسعار التقدير تُخفى عن المستخدم الذي لا يملك صلاحية عرضها.

## Endpoints في Swagger

| Method | Path | الوظيفة |
|---|---|---|
| `POST` | `/api/v1/procurement/purchase-requests` | إنشاء مسودة يدوية مرقّمة ببنودها |
| `GET` | `/api/v1/procurement/purchase-requests/{id}` | قراءة الطلب وبنوده؛ الأسعار تظهر حسب الصلاحية |
| `POST` | `/api/v1/procurement/purchase-requests/{id}/submit` | إرسال المسودة لمحرك الموافقات |

**ملحوظة:** لا يوجد `POST .../{id}/approve`. الموافقة ليست زر endpoint في Procurement؛ Platform يصدر نتيجة، والـconsumer يحدّث الطلب. لذلك Swagger يعرض ثلاث عمليات HTTP للـPR، بينما مسار approval-outcome داخلي عبر الأحداث.

## الاختبارات والتحقق

- قواعد انتقال الحالات والميزانية موجودة في [PurchaseRequestTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/PurchaseRequestTests.cs).
- بحث ملفات الاختبارات الحالي لم يُظهر اختبارًا مخصصًا لتشغيل endpoints الثلاثة مع Platform وPostgreSQL؛ لذا اختبار الـdomain لا يثبت تكامل HTTP أو أن خدمة Platform متاحة في بيئة التشغيل.
- آخر نتيجة مسجلة لاختبارات Procurement Domain في مراجعة الكود: **93 ناجحًا، 0 فاشل**؛ لم أعد تشغيلها أثناء إعداد التقرير.

## الاعتمادات والحدود

- التكامل الفعلي يستخدم عقد `IProcurementPlatformGateway` لأرقام الطلبات والموافقات. يجب أن تكون خدمة Platform وتسجيل العقد وPLT-206/208 جاهزة في بيئة التشغيل؛ التقرير لا يعتبر وجود الواجهة وحده دليلًا على اختبار الربط الحي.
- لا يوجد endpoint مباشر لاعتماد الطلب أو رفضه؛ النتيجة تأتي من حدث Platform.
- لا يغطي هذا التقرير الموافقة على PO أو RFQ؛ لها تدفقها في التذاكر اللاحقة.

## ملفات مرجعية

- [PurchaseRequestEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/PurchaseRequestEndpoints.cs)
- [PurchaseRequestService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/PurchaseRequestService.cs)
- [ApprovalOutcomeConsumer.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/ApprovalOutcomeConsumer.cs)
