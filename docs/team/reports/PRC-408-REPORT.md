# PRC-408 — أحداث أوامر الشراء

**المصدر:** [قائمة التذاكر](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة التذكرة](https://app.notion.com/p/43031d37377981228fc0c6d96ebb0ccf) · [مواصفة Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)

## المطلوب والمنفذ

تعريف أحداث إصدار وتغيير وإلغاء PO مع schema وcontract tests، ليعرف Cost والمستهلكون الآخرون ما حدث. العقود في [PurchaseOrderEvents.cs](../../../backend/src/Modules/Procurement/Procurement.Contracts/Events/PurchaseOrderEvents.cs)، والـschemas في [مجلد الأحداث](../../../backend/src/Modules/Procurement/Procurement.Contracts/Events/Schemas/).

الأحداث هي `procurement.purchase_order.issued.v1` و`procurement.purchase_order.changed.v1` و`procurement.purchase_order.cancelled.v1`. [PurchaseOrderService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/PurchaseOrderService.cs) يكتبها عبر outbox عند انتقالات PO.

## API والاختبارات

التذكرة تخص الأحداث ولا تضيف endpoint مستقلًا؛ مسارات إصدار وتعديل وإلغاء PO موثقة في PRC-407. [PurchaseOrderEventContractTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/PurchaseOrderEventContractTests.cs) يختبر العقود.

مذكرة Notion القديمة تقول إن النشر غير موصل؛ الكود الحالي يحتوي كتابة outbox، لكن هذا الفحص لا يثبت تسليم الحدث للمستهلك وتشغيله end-to-end. نتيجة 52 اختبارًا في المذكرة تاريخية ولم تُعد أثناء كتابة التقرير.
