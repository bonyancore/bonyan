# PRC-405 — سجلات الموردين فوق Core Parties

**التذكرة:** Supplier records مبنية على Core parties، مع جهات الاتصال والحالة.

**المصدر:** [Backend ticket list](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf) · [06 Procurement](https://app.notion.com/p/44a31d37377983fa8e0a011ebd3e16b9)

**ملاحظة عن المصدر:** لم أجد صفحة Notion منفصلة باسم PRC-405؛ الوصف أعلاه من قائمة التذاكر، والتفاصيل من مواصفة Procurement.
**الحالة في الكود الحالي:** supplier profile وواجهات قراءة/تعديل وإدارة حالة موجودة، مع الاعتماد على Core لهوية الطرف وجهات اتصاله وحظره.

## نطاق التذكرة

Procurement لا تنشئ هوية مورد مستقلة عن Core. تحفظ بيانات المورد التي تخص المشتريات، وتعرض بيانات الطرف وجهات الاتصال من Core، وتنسق حالة المورد مع أحداث Core.

## ما ينفذه الكود

- [SupplierProfile.cs](../../../backend/src/Modules/Procurement/Procurement.Core/Domain/Suppliers/SupplierProfile.cs) يحتفظ بحالة Procurement (`candidate`, `approved`, `on_hold`, `blocked`) وحقول الملف التجاري مثل شروط الدفع والائتمان ووقت التوريد والملاحظات.
- [SupplierProfileService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/SupplierProfileService.cs) يقرأ تفاصيل الطرف وجهات اتصاله من Core، ويحدث حقول Procurement، ويمرر الحظر وفك الحظر إلى Core بدل امتلاك قرار الحظر هناك.
- [SupplierPartyEventConsumers.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/SupplierPartyEventConsumers.cs) يزامن إسقاط المورد عند أحداث `PartyCreatedV1` و`PartyUpdatedV1` و`PartyBlockedV1` و`PartyUnblockedV1`، عبر consumers idempotent.
- [SupplierProfileConfiguration.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Persistence/Configurations/SupplierProfileConfiguration.cs) وmigration `20261208120000_AddSupplierProfiles` تنشئ `procurement.supplier_profiles` بمفتاح tenant/party وRLS وقيود القيم والحالات.

## Endpoints في Swagger

| Method | Path | الوظيفة |
|---|---|---|
| `GET` | `/api/v1/procurement/suppliers` | قائمة الموردين مع فلترة بالحالة أو الاسم/الرقم |
| `GET` | `/api/v1/procurement/suppliers/{partyId}/profile` | قراءة الملف وجهات اتصال Core |
| `PATCH` | `/api/v1/procurement/suppliers/{partyId}/profile` | تعديل حقول Procurement الخاصة بالمورد |
| `POST` | `/api/v1/procurement/suppliers/{partyId}/status` | اعتماد أو تعليق أو حظر أو فك حظر |

المسارات تتطلب `procurement.supplier.view` أو `procurement.supplier.manage`؛ تغيير الحالة إلى `on_hold` يحتاج كمان `procurement.supplier.override_status`. جهات الاتصال تُقرأ من Core؛ لا يوجد endpoint هنا لإنشاء جهات الاتصال أو تعديلها.

## الاختبارات والتحقق

- [SupplierProfileTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/SupplierProfileTests.cs) يغطي حظر Core وفك الحظر، استعادة الحالة السابقة، وعدم ضياع سبب الحظر، ورفض قيم الائتمان/المهلة السالبة.
- آخر نتيجة مسجلة لاختبارات Procurement Domain في مراجعة الكود: **93 ناجحًا، 0 فاشل**؛ لم أعد تشغيلها أثناء إعداد التقرير.
- لم أجد في مجموعة الاختبارات الحالية اختبار API أو تكامل يثبت استدعاءات Core الفعلية أو إعادة استهلاك أحداث Core مع قاعدة بيانات حية.

## حدود النطاق

- الهوية وجهات الاتصال مصدرها Core؛ Procurement تحتفظ بإسقاط وحقول شراء فقط.
- مواصفة Procurement الأوسع تشمل عناصر أخرى مثل تصنيفات المورد ومستنداته وتقييمه ومتابعة التوريد. لا أعتبرها منفذة ضمن هذا التقرير لمجرد وجود `SupplierProfile`؛ المطلوب في PRC-405 بحسب قائمة التذاكر هو السجل الأساسي والجهات والحالة.
- جاهزية حظر/فك حظر المورد في بيئة فعلية تعتمد على Core API والأحداث. الكود يستهلك العقود ويتصل بعميل Core؛ الاختبار الوحدوي وحده لا يثبت تشغيل الربط بين الموديولين.

## ملفات مرجعية

- [SupplierEndpoints.cs](../../../backend/src/Modules/Procurement/Procurement.Api/SupplierEndpoints.cs)
- [SupplierProfileService.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Application/SupplierProfileService.cs)
- [SupplierPartyEventConsumers.cs](../../../backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/SupplierPartyEventConsumers.cs)
- [SupplierProfileTests.cs](../../../backend/tests/Modules/Procurement/Procurement.Domain.Tests/SupplierProfileTests.cs)
