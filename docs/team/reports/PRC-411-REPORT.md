# PRC-411 — أحداث جدولة وتنفيذ الدفع

**المصدر:** [قائمة التذاكر](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة التذكرة](https://app.notion.com/p/43031d37377981f3ac1af5aaa464d88a) · [مواصفة Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)

## المطلوب والمنفذ

إرسال أحداث جدولة الدفع إلى Cash؛ مواصفة التدفق تشمل أيضًا التنفيذ والعكس. [PaymentBatchService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/PaymentBatchService.cs) يدير الدفع ويكتب أحداث `payment.scheduled.v1` و`payment.executed.v1` عبر outbox، بما فيها العكس. تصدير ملف البنك CSV للتنزيل اليدوي.

## API

تحت `/api/v1/procurement/payment-batches`: قائمة وإنشاء وقراءة وإرسال واعتماد عبر الحدث وrelease وإلغاء، وتنفيذ/فشل/عكس دفعة وتصدير bank-file. راجع [PaymentBatchEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/PaymentBatchEndpoints.cs). الأحداث نفسها لا تُستدعى كـHTTP endpoint.

## الاختبارات والاعتمادات

- [PaymentAccuracyTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/PaymentAccuracyTests.cs) و[ProcurementLifecycleEventContractTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/ProcurementLifecycleEventContractTests.cs) يغطيان قواعد وأحداث الدفع. نتيجة 93/93 في Notion تاريخية ولم تُعد لهذا التقرير.
- يعتمد التدفق على فواتير صالحة للدفع، وترقيم وموافقات Platform، والتحقق من حساب المورد والفترة المحاسبية.
- مذكرة Notion تذكر اختلاف series `PAY` عن `PRC_PB` وغياب مستهلكي Cash وقت كتابتها. الكود الحالي يتضمن مستهلك Cost لحدث التنفيذ؛ لا يثبت وجوده وحده نجاح التدفق end-to-end، وتحتاج مطابقة Cash والترقيم تحققًا تكامليًا.
