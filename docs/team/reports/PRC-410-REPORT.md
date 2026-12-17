# PRC-410 — فواتير الموردين والمطابقة

**المصدر:** [قائمة التذاكر](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة التذكرة](https://app.notion.com/p/43031d3737798177bfe2d8bee651a350) · [مواصفة Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)

## المطلوب والمنفذ

تسجيل فاتورة المورد ومطابقة بنودها مع PO والاستلام، وتسجيل الفروق والنزاع. [SupplierInvoiceService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/SupplierInvoiceService.cs) يدير التسجيل وإعادة المطابقة وحالات الفاتورة وينشر أحداثها؛ الدومين يحسب المطابقة وتوزيع كميات الاستلام.

## API

تحت `/api/v1/procurement/supplier-invoices`: إنشاء وقائمة وقراءة وتعديل، نتيجة المطابقة وإعادتها، نزاع، hold وrelease، رفض وإلغاء، إرسال للاعتماد وpost. المسارات وصلاحياتها في [SupplierInvoiceEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/SupplierInvoiceEndpoints.cs).

## الاختبارات والحدود

- [GoodsReceiptAndSupplierInvoiceTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/GoodsReceiptAndSupplierInvoiceTests.cs) يغطي قواعد الاستلام والمطابقة. نتيجة 93/93 في Notion تاريخية لمجموعة Procurement ولم تُعد لهذا التقرير.
- تسجيل الفاتورة واعتمادها يحتاجان Platform document gateway؛ الترحيل يحتاج Cost period guard. الخدمة تعيد خطأ اعتماد خارجي عند غياب الواجهات اللازمة.
- توثق Notion وPR #113 نقص credit/debit notes وقبول variance بموافقة وحل النزاع وبعض قرارات الضرائب والمرفقات. يجب اختبار تدفق Cost وCash مع العقود الفعلية قبل اعتباره end-to-end.
