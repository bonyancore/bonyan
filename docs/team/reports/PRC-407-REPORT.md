# PRC-407 — أوامر الشراء والميزانية والاعتماد

**المصدر:** [قائمة التذاكر](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة التذكرة](https://app.notion.com/p/43031d3737798105839ae971f81529b3) · [مواصفة Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)

## المطلوب والمنفذ

إنشاء PO من طلب معتمد أو RFQ، فحص الميزانية، الاعتماد والإصدار، وحفظ إصدار جديد عند التعديل. [PurchaseOrderService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/PurchaseOrderService.cs) يدير التدفق مع Platform؛ الدومين يحسب البنود والخصم والضريبة والمصاريف وجدول التسليم، ويحفظ نتيجة فحص الميزانية المحلية.

## API والبيانات

تحت `/api/v1/procurement/purchase-orders` توجد مسارات القائمة والإنشاء والقراءة وتعديل المسودة، والإرسال والإصدار والتعديل بإصدار جديد والإلغاء. راجع [PurchaseOrderEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/PurchaseOrderEndpoints.cs). الجداول وقيودها وRLS تضاف بمigrations Procurement.

## التحقق والحدود

- [PurchaseOrderTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/PurchaseOrderTests.cs) يغطي قواعد أمر الشراء. نتيجة 93/93 لمجموعة Procurement المذكورة في Notion تاريخية ولم تُعد لهذا التقرير.
- يحتاج التدفق إلى بيانات ميزانية محلية وترقيم واعتماد Platform؛ توفر الواجهات وحده لا يثبت التشغيل بين الموديولات.
- حسب ملاحظات PR #113، تظل عناصر من المواصفة مثل سحب الطلب، تأكيد المورد، الإغلاق الجزئي، المستندات والمتابعة وعمليات الإصدارات الأوسع بحاجة لاستكمال.
