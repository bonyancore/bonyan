# PRC-409 — استلام البضائع

**المصدر:** [قائمة التذاكر](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة التذكرة](https://app.notion.com/p/43031d37377981bba9c6e1a83fbf2705) · [مواصفة Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)

## المطلوب والمنفذ

تسجيل الاستلام مقابل PO، بما فيه التسليم الجزئي وعكس الاستلام. [GoodsReceiptService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/GoodsReceiptService.cs) يدير المسودة والترحيل والعكس، ويتحقق من فترة Cost ويطلب رقم GRN وينشر أحداث الاستلام عبر outbox. الدومين يمسك الكميات المقبولة والمرفوضة وقواعد العكس.

## API

تحت `/api/v1/procurement/goods-receipts`: قائمة وقراءة، إنشاء مسودة ومزامنة bulk، تعديل، post وreverse وdiscard. المسارات وصلاحياتها في [GoodsReceiptEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/GoodsReceiptEndpoints.cs). صفحة Notion التي تقول إن المسارات غير موجودة تصف حالة سابقة.

## الاختبارات والاعتمادات

- [GoodsReceiptAndSupplierInvoiceTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/GoodsReceiptAndSupplierInvoiceTests.cs) يحتوي اختبارات لقواعد الاستلام والفواتير؛ لم تُشغّل لهذا التقرير.
- ترحيل الاستلام يحتاج Platform numbering وCost period guard؛ العكس يحتاج period guard. الخدمة ترجع خطأ اعتماد خارجي عند غيابها.
- يلزم التحقق تكامليًا من الأدلة والمرفقات وإرسال الأحداث إلى Cost وPlanning، ومن التغطية الكاملة لقواعد المواصفة مثل return notes؛ وجود المسارات لا يثبت تحقق هذه الحالات كلها.
