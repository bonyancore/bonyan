# أسئلة مفتوحة وموضوعات معلقة — Bonyan Backend D2 (زياد)

**التاريخ:** 2024-12-08  
**الحالة:** بحاجة إلى توضيح من زياد (D2) وقادة الفريق

---

## 🔴 أسئلة حرجة (يجب الإجابة عليها قبل المتابعة)

### 1️⃣ أين هي PLT-201 (Messaging Library)؟

**ما هي الحاجة:**
- Event Envelope (`IOutbox` interface)
- Idempotent consumer interfaces
- Event contracts وschema validation

**البحث:**
- ✅ تم العثور على `Construction.Messaging` في `src/Shared/`
- ✅ توجد interfaces: `IOutbox`, `OutboxMessage` وغيرها
- ❓ لكن لا توجد PR تاريخية واضحة توضح متى تم إضافتها

**الأسئلة:**
- هل PLT-201 تم تنفيذها بالفعل بشكل مكتمل؟
- هل يوجد tests domain-level للمشروع؟
- هل يتم استخدام `Construction.Messaging` في جميع الموديولات؟

**الإجراء المطلوب:** تقديم ملخص أو PR تاريخية لـ PLT-201

---

### 2️⃣ أين هي PLT-203 (Job Runner / Background Worker)؟

**ما هي الحاجة:**
- Background job execution
- Queue management
- Timeout handling
- Job run tracking

**البحث:**
- ✅ توجد `Construction.Worker` في `Host/`
- ✅ توجد job queues ونماذج
- ❓ لكن لا توجد PR واضحة

**الأسئلة:**
- هل PLT-203 مكتملة؟
- هل الـ Job Runner يعمل مع الـ Events والـ Outbox؟
- هل توجد tests للـ concurrency والـ failure scenarios؟

**الإجراء المطلوب:** ملخص حالة PLT-203

---

### 3️⃣ أين هي PLT-204 (Retry & Dead Letter)؟

**ما هي الحاجة:**
- Exponential backoff
- Dead letter queue
- Event replay
- Error catalogue

**البحث:**
- ✅ توجد commit messages تشير إلى PLT-204
- ✅ Audit log يتم استخدامه لتتبع الأخطاء
- ❓ لكن الـ implementation details غير واضحة

**الأسئلة:**
- هل PLT-204 مكتملة؟
- هل يوجد dead-letter table في database schema؟
- كيف يتم إعادة تشغيل الأحداث الفاشلة؟

**الإجراء المطلوب:** ملخص حالة PLT-204

---

### 4️⃣ أين هي CSH-201 و CSH-202 (Cash Flow)؟

**ما هي الحاجة:**
- Receivables forecast tables
- Payables forecast tables
- 13-week cash position forecast
- Deficit probability analysis

**البحث:**
- ❌ لم نجد أي PR مفتوحة أو مدمجة تتعلق بـ CSH-201/202
- ❌ لا توجد schema changes في الـ migrations

**الأسئلة:**
- هل CSH-201/202 تم تأجيلها؟
- هل هناك branch منفصل؟
- متى سيكون موعد البدء؟

**الإجراء المطلوب:** توضيح الحالة والجدول الزمني

---

### 5️⃣ لماذا PLT-211 (CI/CD) معلق؟

**البحث:**
- ✅ PR #41 موجود لكن open
- ✅ Needs `PLT-112` (Architecture Test Suite)

**الأسئلة:**
- هل PLT-112 مكتملة؟
- هل الـ tests مكتملة وتحتاج فقط إلى الدمج؟
- هل يوجد configuration للـ GitHub Actions؟

**الإجراء المطلوب:** توضيح dependencies

---

## ⚠️ أسئلة توضيحية (أقل استعجالية)

### 6️⃣ CST-203 و CST-204 — لماذا معلقة؟

**الوضع:**
- PR #96: CST-203 (Cost Ledger Consumers) — جاهزة؟
- PR #95: CST-204 (Earned Value) — جاهزة؟

**الأسئلة:**
- هل هذه الـ PRs في حالة "Ready for Review"؟
- هل هناك comments أو blockers؟
- هل يمكن دمجها الآن أم تحتاج Mohamed ينهي شيء أولاً؟

**الإجراء المطلوب:** تحديد حالة كل PR وما هو المطلوب لدمجه

---

### 7️⃣ CSH-201 الاعتماديات — أي الأحداث مطلوبة؟

**الحاجة:**
- Receivables: من CON-105 (Contract approval events)
- Payables: من PRC-410 (Supplier invoice matched events)

**الأسئلة:**
- هل CON-105 تم تنفيذها؟
- هل events قيد الاستخدام؟
- ما هي الـ schemas المطلوبة؟

**الإجراء المطلوب:** تتبع الاعتماديات

---

### 8️⃣ PLT-209 (Notifications) — هل مكتملة بالكامل؟

**البحث:**
- ✅ PR #22 مدمجة
- ✅ توجد notification model وpreferences

**الأسئلة:**
- هل الـ email و in-app notifications تعملان؟
- هل اللغة الثنائية (AR/EN) مدعومة؟
- هل يوجد tests للـ delivery؟

**الإجراء المطلوب:** تقديم ملخص الحالة

---

### 9️⃣ Contracts و OpenAPI — هل محدثة مع جميع الأحداث؟

**الحاجة:**
- Event schemas في `contracts/`
- OpenAPI specs متزامنة مع الـ APIs

**الأسئلة:**
- هل جميع الأحداث موثقة في `contracts/events/`؟
- هل OpenAPI specs كاملة ودقيقة؟

**الإجراء المطلوب:** مراجعة contracts completeness

---

### 🔟 Testing Strategy — هل الـ E2E tests موجودة؟

**الحاجة:**
- Scenario tests: order → purchase → receipt → invoice → payment
- Tenant isolation tests
- Concurrency tests

**البحث:**
- ✅ توجد `GoldenProject.Tests`
- ✅ توجد `Tenant.Isolation.Tests`
- ⏳ E2E flow tests نقص واضح؟

**الأسئلة:**
- هل هناك scenario tests شاملة؟
- هل تغطي جميع الموديولات معاً؟

**الإجراء المطلوب:** تعريف E2E test coverage

---

## 📋 Blocking Issues

### للعمل الحالي:

| المشكلة | الأثر | الأولوية | الحل المقترح |
|--------|------|--------|-----------|
| CSH-201/202 غير موجودة | Cash module غير مكتمل | 🔴 High | توضيح مع زياد متى البدء |
| PLT-211 معلق | CI/CD غير جاهز | 🟡 Medium | تكمل PLT-112 اولاً |
| PLT-201/203/204 غير واضح | Messaging unclear | 🟡 Medium | ملخص تفصيلي لكل واحدة |

---

## 🎯 الخطوات التالية

### فورياً (اليوم/الغد):
1. [ ] اسأل زياد عن PLT-201, PLT-203, PLT-204 بالتفصيل
2. [ ] اسأل عن CSH-201, CSH-202 — هل تم التأجيل؟
3. [ ] اسأل عن PLT-211 — ما هي الـ blockers؟

### خلال 24 ساعة:
1. [ ] ادمج PR #95, #96, #102, #100 إذا كانت جاهزة
2. [ ] راجع CST-203, CST-204 بالتفصيل
3. [ ] تأكد من جميع الأحداث موثقة في contracts

### خلال أسبوع:
1. [ ] كمّل E2E test scenarios
2. [ ] اختبر التدفق كاملاً (order → cash)
3. [ ] حضّر PLT-211 و CI/CD

---

## 📞 جهات الاتصال

**زياد (D2 - Platform Services, Cost, Cash):**
- سؤال: أين PLT-201, PLT-203, PLT-204, CSH-201, CSH-202?
- Expected: ملخص الحالة + جدول زمني

**قائد الفريق (نجم أو Amr):**
- سؤال: هل هناك توازي في العمل بين الموديولات؟
- Expected: تحديث على الأولويات و dependencies

---

**تم بواسطة:** Kiro AI  
**ملخص:** ⚠️ **5 أسئلة حرجة + 5 توضيحية بحاجة لإجابة**
