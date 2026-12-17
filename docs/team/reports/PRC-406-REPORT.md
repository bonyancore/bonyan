# PRC-406 — RFQ وعروض الأسعار والمقارنة

**المصدر:** [قائمة التذاكر](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [مذكرة التذكرة](https://app.notion.com/p/43031d37377981e7838aef13e7332924) · [مواصفة Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)

## المطلوب والمنفذ

طلب عروض أسعار يدوي: دعوة الموردين وتسجيل عروضهم، ثم المقارنة والترسية. [RfqService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/RfqService.cs) يدير التدفق، و[حساب المقارنة](../../../backend/src/Modules/Procurement/Procurement.Core/Domain/RequestsForQuotation/QuoteComparisonCalculator.cs) يرتب العروض. الترسية تنشئ مسودة PO، وتوجد مراجعات للعروض ولقطة مقارنة مجمدة.

## API والبيانات

المسارات مسجلة تحت `/api/v1/procurement/rfqs`: إنشاء وعرض، دعوات وإرسال، عروض ومراجعات، تمديد وإغلاق وإعادة فتح، مقارنة وتجميد وترسية وإلغاء. التفاصيل والصلاحيات في [RfqEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/RfqEndpoints.cs). جداول RFQ وquotes تحفظ في Procurement مع migrations وRLS.

## التحقق والحدود

- [RfqTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/RfqTests.cs) و[QuoteComparisonCalculatorTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/QuoteComparisonCalculatorTests.cs) يغطّيان منطق الدومين والمقارنة.
- نتيجة 93/93 المذكورة في Notion تاريخية لمجموعة Procurement كاملة؛ لم تُشغّل مجددًا لهذا التقرير.
- الإنشاء وتسجيل العروض يحتاجان ترقيم Platform للـ`PRC_RFQ` و`PRC_QT`. الخدمة ترجع خطأ اعتماد خارجي إذا واجهة الترقيم غير مسجلة؛ وجود endpoint لا يثبت نجاح التدفق كاملًا.
- ملاحظات PR #113 تسجل وجود قواعد وAPI coverage متبقية؛ لا يعتبر هذا التقرير التذكرة مطابقة بالكامل.
