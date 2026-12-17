# PRC-401 — Purchase Request aggregate and state machine

**التذكرة:** بناء الـPurchase Request كـaggregate له حالات وقواعد انتقال ثابتة، مع unit tests.

**المصدر:** [Backend ticket list](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة PRC-401](https://app.notion.com/p/42731d3737798103a4e9f49e690c3567) · [06 Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)
**الحالة في الكود الحالي:** منطق الـdomain موجود ومغطى باختبارات وحدات. التذكرة نفسها لا تطلب endpoints.

## نطاق التذكرة

الـPurchase Request هو طلب داخلي لشراء احتياج مشروع، والـaggregate هو الكائن الذي يحافظ على صحة الطلب وكل بنوده معًا. المطلوب كان دورة حياة الطلب والبنود وقواعدها، مع الاعتماد على fakes عند اختبار الاعتمادات الخارجية.

## ما ينفذه الكود

- [PurchaseRequest.cs](../../../backend/src/Modules/Procurement/Procurement.Core/Domain/PurchaseRequests/PurchaseRequest.cs) يدير إنشاء الطلب، الإرسال للموافقة، القبول والرفض والإلغاء، ويحسب الحالة الإجمالية حسب حالة البنود.
- [PurchaseRequestItem.cs](../../../backend/src/Modules/Procurement/Procurement.Core/Domain/PurchaseRequests/PurchaseRequestItem.cs) يدير مسار التوريد والكميات المطلوبة والمأمور بها والمستلمة.
- قواعد الميزانية: `HardBlock` يمنع الإرسال/الموافقة، و`SoftOverrun` يحتاج سببًا عند الموافقة.
- الرفض والإلغاء يحتاجان سببًا؛ لا يمكن إلغاء طلب عليه كمية صادرة في أمر شراء.
- قواعد المسارات تشمل المسار الافتراضي `AutoSourcing` أو `ManualRfq`، وتدعم `DirectPo`؛ `FrameworkCallOff` غير مدعوم في المرحلة الحالية.
- التكرار يتسجل كعلامة للمراجعة ولا يوقف الطلب تلقائيًا، ومسح العلامة يحتاج ملاحظة. تغييرات الطلب تُراجع قبل تطبيقها لتجنب تحديث جزئي لو بند واحد غير صالح.

## API وSwagger

PRC-401 لا تضيف API. واجهات الطلب الموجودة الآن أضيفت ضمن API work (PRC-403):

- `POST /api/v1/procurement/purchase-requests` لإنشاء مسودة.
- `GET /api/v1/procurement/purchase-requests/{id}` لقراءة الطلب وبنوده.
- `POST /api/v1/procurement/purchase-requests/{id}/submit` لإرساله للموافقة.

لا يوجد endpoint مباشر لاعتماد الطلب أو تنفيذ كل انتقالات البنود؛ قرار الموافقة يصل كحدث من Platform.

## الاختبارات والتحقق

- [PurchaseRequestTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/PurchaseRequestTests.cs) يغطي إنشاء الطلب، قواعد الإرسال والميزانية، الموافقة والرفض والإلغاء، الكميات، التكرار وحالات البنود.
- آخر نتيجة مسجلة لمجموعة اختبارات Procurement Domain في مراجعة الكود: **93 ناجحًا، 0 فاشل**. لم أعد تشغيل الاختبارات أثناء كتابة التقارير؛ هذه اختبارات domain وليست اختبار HTTP أو PostgreSQL تكامليًا.

## ما يظل خارج التذكرة

- إضافة endpoints وربط الصلاحيات ليست ضمن PRC-401؛ تُراجع تحت PRC-403.
- ربط التوريد والاستلام بالـRFQ وPO والأحداث الفعلية يتم في التذاكر اللاحقة.
- تفاصيل ملف PRC-401 في Notion تاريخية، لذلك وصف الملفات والواجهات أعلاه مبني على الـsnapshot الحالي للكود، لا على البرانش القديم المذكور في المذكرة.

## ملفات مرجعية

- [PurchaseRequest.cs](../../../backend/src/Modules/Procurement/Procurement.Core/Domain/PurchaseRequests/PurchaseRequest.cs)
- [PurchaseRequestItem.cs](../../../backend/src/Modules/Procurement/Procurement.Core/Domain/PurchaseRequests/PurchaseRequestItem.cs)
- [PurchaseRequestTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/PurchaseRequestTests.cs)
