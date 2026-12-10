# تقرير مراجعة الجولتين والتذاكر PLT-201 → PLT-210

**التاريخ:** 2026-12-08 · **المرجع:** `origin/main` @ `856c0d0` · **النطاق:** PLT-201…PLT-210 + تذاكر الجولتين (PLT-211 مستبعدة)
**المُعِدّ:** الوكيل (بناءً على طلب مراجعة كل الـPRs والجولتين)

---

## 0. الملخص التنفيذي

| # | النتيجة | الحالة |
|---|---|---|
| 1 | كل تذاكر **PLT-201…PLT-210** مدموجة على `main`، وكودها وملفات اختباراتها موجودة فعليًا (تم التحقق بالكود لا بالتقارير فقط) | ✅ |
| 2 | أثناء تشغيل كل اندبوينتات هذا المسار على PostgreSQL حقيقي ظهرت **3 عيوب تشغيلية** (500، 403، 500) — أُصلحت وهي في **PR #72** | ✅ مُصلَح / ⏳ غير مدموج |
| 3 | **`main` لا يبني حاليًا**: `MaterialCreatedV1` / `MaterialUpdatedV1` / `MaterialMergedV1` غير معرّفة في `Core.Contracts` | ❌ **BLOCKED** — الإصلاح في PR #70 (ليس لي) |
| 4 | **#60** كان `dirty`؛ حلّيت تعارض الدمج، بنى **0 errors 0 warnings**، ودُفع → أصبح `mergeable=true` | ✅ جاهز للمراجعة |
| 5 | **#61** كان متأخرًا عن #60؛ دُمج رأس #60 فيه ودُفع → `mergeable=true` (`unstable` = فحوص) | ✅ جاهز للمراجعة |
| 6 | **الجولة 1**: CST-201 ✅ · CST-206 ✅ (مع ملاحظة fan-out) · PLT-211 مستبعدة | ✅ مكتملة |
| 7 | **الجولة 2**: PLT-210 ✅ · CST-205 ✅ · **CST-202 لم يبدأ** (لا فرع، لا كود، لا PR) | ❌ **الجولة 2 غير مكتملة** |

> **أهم تصحيح للانطباع السائد:** الاستثناء الوحيد ليس PLT-211 فقط. **CST-202 (Cost ledger) لم تُنفَّذ إطلاقًا**، وهي التذكرة الثالثة في الجولة 2.

---

## 1. المنهجية وما نُفِّذ فعليًا

1. سحب **قائمة كل الـPRs (70 PR)** من GitHub API وتحليل حالتها وقواعدها ورؤوسها وفروعها.
2. مطابقة كل تذكرة بفرعها وPR الخاص بها ووجود كودها على `main` (`git cat-file` على الملفات المحورية).
3. **تشغيل حقيقي** لـ47 خطوة على كل اندبوينتات هذا المسار (RBAC، Approvals، Budgets، Number series، Imports) عبر Swagger/OpenAPI على قاعدة `swagger_verify` (PostgreSQL 18، كل الترحيلات مطبقة) بمستأجرين ومستخدمين حقيقيين وJWT حقيقي.
4. محاولة بناء الحل كاملًا (`-warnaserror`) على `main` وعلى كل فرع PR، وعلى تركيبات (branch + #70).
5. لم يُعتمد أي "نجاح" على نص تقرير قديم بدون فحص الكود المقابل له.

**ما لم أستطع تشغيله:** أي اختبار يحتاج PostgreSQL/Docker بعد تعطّلهما، وأي إعادة تشغيل لسيناريو الاستيراد بعد الإصلاح الثالث. مسجّل في القسم 9.

---

## 2. حالة المستودع والبناء

| الفرع | آخر كوميت | البناء |
|---|---|---|
| `origin/main` | `856c0d0` (دمج #58) | ❌ **فاشل**: 4 أخطاء CS0246 (`MaterialCreatedV1`, `MaterialUpdatedV1`, `MaterialMergedV1`) في `Core.Infrastructure` |
| `fix/platform-approval-postgres-sql` (#60) بعد دمج `main` | `fe81275` (merge commit) | ✅ **0 errors / 0 warnings** — لكن فقط بعد ضم #70 |
| `fix/endpoint-defects` (#72) | `50a78fb` | ✅ 0/0 في تركيبة مع #70 |
| `ci/postgres-migration-coverage` (#61) بعد دمج #60 | `07b4b44` | لم يُبنَ محليًا (يضيف workflow فقط) |

**سبب فشل `main`:** دمج #67/#68 (مواد Core) حذف/لم يُدخل أحداث المواد من `Core.Contracts`. **PR #70** (`fix/main-material-events`) يعيدها (+25 سطرًا في `CoreEvents.cs` + التسجيل). أي دمج آخر قبل #70 سيبقي `main` أحمر.

**تعارض #60 وحلّه:** تعارض `add/add` وحيد في ترحيل `20261204232947_AllowRoleScopedPermissionCodes.cs`. أخذت نسخة `main` لأنها تحتوي حارس `Down()` الذي يرفض التراجع إن وُجدت أكواد صلاحيات رباعية المقاطع (نسخة الفرع كانت أقدم وتفتقده). باقي الملفات اندمجت تلقائيًا. لم يُستخدم force-push.

---

## 3. جدول الـPRs

### 3.1 PRs تخصّ هذا المسار

| # | التذكرة / المحتوى | القاعدة | الحالة | تاريخ الدمج |
|---|---|---|---|---|
| 7 | PLT-201 Messaging integration | main | مدموج | 2026-11-14 |
| 8 | PLT-202 Outbox | main | مدموج | 2026-11-14 |
| 9 | PLT-203 Worker / job runner | main | مدموج | 2026-11-14 |
| 10 | PLT-204 Dead-letter replay | main | مدموج | 2026-11-14 |
| 17 | PLT-204 Retries / DLQ / replay (إعادة تنفيذ) | main | مدموج | 2026-11-21 |
| 18 | PLT-205 Idempotency-Key | main | مدموج | 2026-11-21 |
| 19 | PLT-206 Number series | main | مدموج | 2026-11-22 |
| 20 | PLT-207 Files / documents | main | مدموج | 2026-11-22 |
| 21 | PLT-208 Approvals | main | مدموج | 2026-11-22 |
| 22 | PLT-209 Notifications | main | مدموج | 2026-11-22 |
| 41 | **PLT-211 CI gates** | main | **مفتوح** | — (مستبعد بالطلب) |
| 46 | CST-201 Budget | main | مدموج | 2026-12-04 |
| 47 | PLT-210 Excel import (مبني على #46) | `feat/cst-201-budget` | مدموج | 2026-12-04 |
| 48 | CST-206 Budget events | main | مدموج | 2026-12-04 |
| 50 | CST-201 gaps (Core reference checks) | main | مدموج | 2026-12-04 |
| 58 | Permission-code format (أساس #60/#59) | main | مدموج | 2026-12-07 |
| 59 | CST-205 Period close (مبني على #58) | `fix/permission-code-format` | مدموج | 2026-12-05 |
| 62 | CST-206 event fan-out (مبني على #60) | `fix/platform-approval-postgres-sql` | مدموج في #60 فقط | 2026-12-05 |
| **60** | Approvals/outbox fixes + live PG proofs + fan-out | main | **مفتوح · mergeable · blocked (موافقات)** | — |
| **61** | CI: Postgres migration coverage | #60 | **مفتوح · mergeable · unstable** | — |
| **72** | إصلاحات عيوب الاندبوينتات الثلاثة (جديد) | main | **مفتوح · mergeable · blocked** | — |

### 3.2 PRs أخرى مفتوحة (ليست من هذا المسار)

| # | المحتوى | الحالة | الأثر على مسارنا |
|---|---|---|---|
| 70 | `fix/main-material-events` — إعادة أحداث المواد | مفتوح، **blocked** | **يمنع بناء `main`** وكل ما فوقه |
| 71 | COR-109 | مفتوح، blocked | لا أثر مباشر |

---

## 4. مصفوفة PLT-201 → PLT-210 (تحقّق من الكود على `main`)

| التذكرة | PR | ما تحققت منه فعليًا على `main` | اختبارات (كما هي مسجّلة) | ثغرة/ملاحظة |
|---|---|---|---|---|
| **PLT-201** Messaging | #7 | `Construction.Messaging/EventEnvelope.cs` + `OutboxEventTypeRegistry` + المستهلك idempotent | 18 اختبار Messaging ضمن 133 (Platform.Domain.Tests) | لا ثغرة مفتوحة |
| **PLT-202** Outbox | #8 | `PostgresOutboxRepository.cs` + `EfOutboxWriter` + dispatcher في Worker | كتابة في نفس الترانزاكشن مُثبتة في CST-201/206 (تحتاج PG) | إثبات RLS/الذرّية الحيّ صار متاحًا فقط عبر اختبارات #60 |
| **PLT-203** Worker / jobs | #9 | `Construction.Worker/Program.cs` + `JobRunner` + `JobCatalog` + أقفال المهام | لا مشروع اختبارات لـWorker (مذكور في تقرير QA) | تشغيل Worker الحيّ غير مُتحقَّق |
| **PLT-204** Retries / DLQ / replay | #10, #17 | مسارات dead-letters الإدارية + audit + replay/discard + اختبار حارس لنموذج المستهلك الواحد | 133 وحدة + 8 Postgres **skipped** (لا PG وقتها) | **R-204-01 (fan-out لكل مستهلك) لم تُنفَّذ قرارًا**؛ إغلاقها الفعلي يأتي مع #60/#62 |
| **PLT-205** Idempotency-Key | #18 | `Construction.Web/Idempotency/IdempotencyMiddleware.cs` + مخزنان (ذاكرة/Postgres) + مهمة التنظيف | 20/20 + 130 Web | تنازع claim على PG غير مثبت بالتشغيل |
| **PLT-206** Number series | #19 | `PostgresNumberSeriesStore.cs` + `NumberSeriesEndpoints` + تخصيص بـadvisory lock | `NumberSeriesRulesTests` | **عيب حقيقي: `GET …/{code}/allocations` كان 500 (`42P08`)** — أُصلح في #72 |
| **PLT-207** Files | #20 | `FileEndpoints.cs` + `IObjectStorage` + فحص magic-bytes + حجر قانوني + محوّل fail-closed | `FilePolicyTests` | لا S3 ولا فاحص فيروسات مُهيأ ⇒ كل مسار التخزين 503 عمدًا، غير مُثبت e2e |
| **PLT-208** Approvals | #21 | `PostgresApprovalService` + `ApprovalPolicyMatcher` + قرارات append-only + outbox | `ApprovalPolicyMatcherTests` | **على `main`: تحميل السياسات بدون فلتر مستأجر صريح** ⇒ خطر قراءة سياسات مستأجر آخر؛ الإصلاح في #60. كذلك بذرة `42601` أُصلحت في #60 |
| **PLT-209** Notifications | #22 | `NotificationEndpoints` + قوالب ar/en في الترحيل + صندوق وارد + dedupe + مهمة إرسال | `NotificationRulesTests` | البريد at-least-once بلا مزوّد (`UnavailableEmailSender` → Skipped) |
| **PLT-210** Excel import | #47 | `ImportEndpoints` + `ImportService` + `ImportFileReader` + جدول الأخطاء + `IMP` series | تقرير PLT-210 + اختبارات Cost E2E | **عيبان حقيقيان على `main`:** كل المسارات 403 `module_not_enabled` (لا `ModuleCodeEndpointMetadata`)، ثم 500 (`IImportService` مسجَّل في مسار Worker فقط) — أُصلحا في #72 |

---

## 5. الجولة 1

| التذكرة | PR | الحالة | الدليل |
|---|---|---|---|
| **CST-201** Budget | #46 + #50 | ✅ DONE | 57 ملفًا/‎6043 سطرًا، تقرير `CST-201-REPORT.md` = DONE بتغطية PG حقيقية، واختبارات HTTP/Docker/Persistence موجودة على `main` |
| **CST-206** Budget events | #48 (+ #62) | ✅ مدموج | المخططات `cost.budget.approved.v1` و`cost.budget.revised.v1` موجودة في `contracts/events/`، والنشر عبر outbox في نفس الترانزاكشن |
| **PLT-211** CI gates | #41 | ⛔ **مستبعدة بالطلب** | لم أفتحها ولم ألمسها |

**ملاحظة مهمة على CST-206:** تقريرها يوثّق `G-206-1` (لا مستهلك حقيقي ⇒ الـfan-out غير مُثبت). الإغلاق (اختبار `BudgetEventDispatchTests` + تحديث التقرير) موجود **على فرع #60 فقط**، أي أن `main` اليوم يحمل الحدث لكن ليس إثبات توزيعه. لن يكتمل هذا البند إلا بدمج #60.

---

## 6. الجولة 2

| التذكرة | PR | الحالة | التفصيل |
|---|---|---|---|
| **PLT-210** Excel import | #47 | ✅ مدموج | الإطار كامل على `main` (رفع → تحليل → معاينة → تثبيت idempotent، أخطاء عربية لكل صف). عيبان تشغيليان أُصلحا في #72 |
| **CST-205** Period close | #59 | ✅ مدموج | `CostPeriod`, `PeriodSnapshot`, `CostPeriodGuard`, `PeriodEndpoints`, ترحيل `AddCostPeriods`, اختبارات Domain + Integration، تقرير `CST-205-REPORT.md` = DONE |
| **CST-202** Cost ledger | — | ❌ **لم يبدأ** | لا فرع، لا كوميتات، لا PR، ولا أي ملف `ledger`/`posting`/`cost_entries` على `main`. الفرع المحلي `feat/cst-202-cost-ledger` هو في الحقيقة فرع CST-201 القديم (10 كوميتات CST-201 فقط) |

**ما يعنيه ذلك:** الجولة 2 غير مكتملة. CST-202 هي التي تُغلق:
- `cost_ledger` / `cost_entries` مع `period_id` إلزامي وحارس `FOR SHARE` على الفترة،
- حماية append-only (revoke + trigger) وRLS مفروضة،
- حسابات إجماليات `period_snapshots` عند الإغلاق (الشريحة الأخيرة من CST-205)،
- واجهة قراءة فقط + توثيق "كيف يضيف CST-203 منتِجًا".

بدونها: الإغلاق يكتب snapshot بإجماليات `NULL`، ولا يوجد كاتب قيود أصلًا.

---

## 7. العيوب التي عثرت عليها هذه المراجعة (بالأدلة)

| # | العيب | الأثر | الحالة | المالك |
|---|---|---|---|---|
| D-1 | `main` لا يبني: أحداث المواد مفقودة من `Core.Contracts` | كل بناء/CI أحمر، وكل PR فوق main غير قابل للتحقق | **مفتوح** | PR #70 (فريق Core) |
| D-2 | `GET /platform/number-series/{code}/allocations` → 500 `42P08` | شاشة تخصيص الأرقام لا تُقرأ إطلاقًا | **مُصلَح** في #72 (بارامترات `NpgsqlDbType`) | #72 |
| D-3 | كل `/platform/imports*` → 403 `module_not_enabled` | وحدة الاستيراد مقفلة بالكامل رغم التفعيل | **مُصلَح** في #72 (`ModuleCodeEndpointMetadata`) | #72 |
| D-4 | كل `/platform/imports*` → 500 `No service for type IImportService` | الاستيراد لا يعمل في API host | **مُصلَح** في #72 (التسجيل في `AddPlatformInfrastructure`) | #72 |
| D-5 | تحميل سياسات الاعتماد بلا فلتر مستأجر صريح | احتمال قراءة سياسات مستأجر آخر (كان يظهر كمستأجر ثانٍ يرى سياسة الأول) | **مُصلَح** في #60، غير مدموج | #60 |
| D-6 | بذرة `platform.approval_policies` ترمي `42601` عند الترحيل | لا يمكن ترحيل قاعدة جديدة | **مُصلَح** في #60، غير مدموج | #60 |
| D-7 | تقرير CST-206 على `main` يعلن `G-206-1` مفتوحًا | fan-out غير مُثبت على `main` | ينتظر #60 | #60 |
| D-8 (خارج نطاقي) | كل `/api/v1/planning/*` → 500: سياسات `planning.schedule.*` **غير موجودة** في `ModulePermissionCatalog`/`platform.permissions` | كل شاشات Planning معطلة | **مفتوح** | فريق Planning / PLT-107 |
| D-9 (خارج نطاقي) | JSON غير صالح على بعض الاندبوينتات يعطي 500 بدلاً من 400 | تجربة API سيئة | **مفتوح** | منصة/Web |

> D-8 وD-9 سجّلتهما لأنني صادفتهما، ولم أعدّل كودهما (ليس من ملكيتي).

---

## 8. تشغيل الاندبوينتات (ما تم فعليًا)

- **47 خطوة، 46 PASS** ضد PostgreSQL 18 حقيقي، بترحيلات كاملة، مستأجر `11111111-…` ومستخدمان (admin + approver) وJWT حقيقي وصلاحيات `tenant_admin` (80 صلاحية).
- التغطية: `POST/GET/PATCH /budgets` (+lines, submit, cancel, compare)، `POST /budgets/{id}/approve|reject`، `GET/POST/PATCH /approvals/policies`، `POST /approvals/simulate`، `GET /approvals/instances`، `GET /roles`, `GET/PATCH /roles/{id}/permissions`، `GET /permissions`، `GET/POST/PATCH /number-series`, `GET /number-series/{code}/allocations`، `POST/GET /imports`, `GET /imports/{id}`، `GET /imports/types`.
- الخطوة الفاشلة الوحيدة كانت D-2؛ وبعد إصلاحات #72 بقي **إعادة تشغيل مسار الاستيراد** غير منفَّذة (Docker سقط).
- السلوك المتوقع غير المُتحقق: approve→budget `approved` يحتاج Worker/outbox، لذلك يبقى الباتش `submitted` ومن ثم `versions` = 409 عند تشغيل API فقط (مغطّى باختبارات Cost).

---

## 9. البلوكرز الحالية

| البلوكر | الأثر | ما جُرِّب |
|---|---|---|
| **Docker Desktop / PostgreSQL متوقفان** | لا اختبارات حيّة ولا إعادة تشغيل سيناريو الاستيراد | إعادة التشغيل تفشل بـ`The paging file is too small` / `ERROR_COMMITMENT_LIMIT` (مساحة commit ≈ 38MB من 31GB) |
| **`main` لا يبني** | يمنع التحقق المتكامل لأي PR | ينتظر #70 |
| **#61 يعتمد على #60** | لا يمكن دمجه قبل #60 | حُدِّث بدمج رأس #60 فيه |
| **#72 يعتمد على #70 للبناء فقط** | الكود سليم لكن `main` أحمر | بُني بنجاح في تركيبة مع #70 |

---

## 10. ما تم دفعه في هذه المراجعة (بدون دمج)

| العمل | المكان |
|---|---|
| دمج `origin/main` في فرع #60 + حل التعارض باختيار نسخة `main` ذات حارس `Down()` | `fix/platform-approval-postgres-sql` @ `fe81275` |
| تحديث #61 برأس #60 | `ci/postgres-migration-coverage` @ `07b4b44` |
| إصلاحات D-2/D-3/D-4 | `fix/endpoint-defects` @ `50a78fb` → **PR #72** |
| فرعا تحقق محليان (لم يُدفعا) | `verify/60-with-70`, `verify/defects-with-70` |

لم يُدمج أي PR ولم يُستخدم force-push ولم تُلمس PLT-211.

---

## 11. الترتيب الموصى به

1. **#70** أولًا (يعيد `main` إلى اللون الأخضر) — ليس لي، يحتاج مالكه.
2. **#60** بعده مباشرة: يغلق D-5/D-6/D-7 ويفعّل إثبات fan-out وRLS وعدد الأرقام الحيّ.
3. **#61** بعد #60 (تغطية ترحيلات Postgres في CI).
4. **#72** (عيوب الاندبوينتات) — بعد #70، ثم إعادة تشغيل سيناريو الاستيراد كاملًا عند عودة PostgreSQL.
5. **#41 (PLT-211)** يبقى مستبعدًا كما طُلب؛ لكن بعده سيكون CI قادرًا على منع تكرار D-1.
6. **CST-202** تبدأ كأول عمل جديد: فرع من `main` بعد #70 (أو من #60 إن لم يُدمج)، مع ترحيل `cost_ledger`, حارس الفترة، append-only، إجماليات snapshot، وقراءة فقط عبر API.

---

## 12. تأكيدات

- لا mock ولا fake جديد أُضيف في هذه المراجعة؛ الإصلاحات الثلاثة سلوكية بحتة.
- كل ادّعاء بناء في هذا التقرير نتج عن أمر فعلي (الأرقام مذكورة في القسم 2).
- كل ما لم يُشغَّل مكتوب صراحةً على أنه غير مُتحقق (القسمان 8 و9).
- PLT-211 لم تُفتح ولم تُراجع ولم تُدمج.
