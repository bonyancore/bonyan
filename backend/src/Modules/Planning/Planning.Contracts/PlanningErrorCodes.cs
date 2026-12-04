namespace Construction.Planning.Contracts;

public static class PlanningErrorCodes
{
    public const string ScheduleNotFound = "planning.schedule_not_found";
    public const string ScheduleExists = "planning.schedule_exists";
    public const string ActivityNotFound = "planning.activity_not_found";
    public const string DependencyNotFound = "planning.dependency_not_found";
    public const string ScheduleNameRequired = "planning.schedule_name_required";
    public const string ActivityNameRequired = "planning.activity_name_required";
    public const string ActivityInvalid = "planning.activity_invalid";
    public const string ActivityReferenceInvalid = "planning.activity_reference_invalid";
    public const string ActivityDuplicate = "planning.activity_duplicate";
    public const string ActivityScheduleMismatch = "planning.activity_schedule_mismatch";
    public const string ActivityHasChildren = "planning.activity_has_children";
    public const string ActivityHasDependencies = "planning.activity_has_dependencies";
    public const string DependencyInvalid = "planning.dependency_invalid";
    public const string DependencyDuplicate = "planning.dependency_duplicate";
    public const string DependencyCycle = "planning.dependency_cycle";
    public const string ScheduleFrozen = "planning.schedule_frozen";
    public const string ScheduleIdentityInvalid = "planning.schedule_identity_invalid";
    public const string ScheduleDateRequired = "planning.schedule_date_required";
    public const string DataDateInvalid = "planning.data_date_invalid";
    public const string ActivityIdentityInvalid = "planning.activity_identity_invalid";
    public const string ActivityWbsRequired = "planning.activity_wbs_required";
    public const string ActivityCodeRequired = "planning.activity_code_required";
    public const string ActivityTypeInvalid = "planning.activity_type_invalid";
    public const string ActivityDurationInvalid = "planning.activity_duration_invalid";
    public const string ActivityDatesInvalid = "planning.activity_dates_invalid";
    public const string ActivityQuantityInvalid = "planning.activity_quantity_invalid";
    public const string ActivityQuantityUnitPairRequired = "planning.activity_quantity_unit_pair_required";
    public const string ActivityNotEditable = "planning.activity_not_editable";
    public const string ActivityParentInvalid = "planning.activity_parent_invalid";
    public const string ActivityHierarchyDepthExceeded = "planning.activity_hierarchy_depth_exceeded";
    public const string SummaryCannotHaveWorkPackage = "planning.summary_cannot_have_work_package";
    public const string WorkPackageRequired = "planning.work_package_required";
    public const string MilestoneDurationInvalid = "planning.milestone_duration_invalid";
    public const string SummaryDurationDerived = "planning.summary_duration_derived";
    public const string DependencyIdentityInvalid = "planning.dependency_identity_invalid";
    public const string DependencyLagInvalid = "planning.dependency_lag_invalid";
    public const string DependencyScheduleMismatch = "planning.dependency_schedule_mismatch";
    public const string SummaryDependencyInvalid = "planning.summary_dependency_invalid";
    public const string CalculationRunIdentityInvalid = "planning.calc_run_identity_invalid";
    public const string CalculationResultIncomplete = "planning.calculation_result_incomplete";
    public const string DependencyInvalidInput = "planning.dependency_invalid_input";
    public const string SummaryChildrenInvalid = "planning.summary_children_invalid";
    public const string SummaryChildrenRequired = "planning.summary_children_required";

    public static readonly IReadOnlyDictionary<string, (string En, string Ar)> Messages =
        new Dictionary<string, (string En, string Ar)>
        {
            [ScheduleNotFound] = ("The schedule was not found.", "الجدول الزمني غير موجود."),
            [ScheduleExists] = ("A working schedule already exists for this project.", "يوجد جدول زمني للمشروع بالفعل."),
            [ActivityNotFound] = ("The activity was not found.", "النشاط غير موجود."),
            [DependencyNotFound] = ("The dependency was not found.", "علاقة النشاط غير موجودة."),
            [ScheduleNameRequired] = ("A schedule name is required.", "اسم الجدول الزمني مطلوب."),
            [ActivityNameRequired] = ("An Arabic or English activity name is required.", "اسم النشاط بالعربي أو الإنجليزي مطلوب."),
            [ActivityInvalid] = ("The activity values are invalid.", "بيانات النشاط غير صالحة."),
            [ActivityReferenceInvalid] = ("The work package or zone could not be verified for this project.", "تعذر التحقق من حزمة العمل أو المنطقة التابعة للمشروع."),
            [ActivityDuplicate] = ("The WBS or activity code already exists in this schedule.", "كود النشاط أو تقسيم العمل موجود بالفعل في الجدول."),
            [ActivityScheduleMismatch] = ("The activity must belong to the same project and schedule.", "النشاط لازم يكون تابعاً لنفس المشروع والجدول."),
            [ActivityHasChildren] = ("Remove the activity's child activities first.", "احذف الأنشطة الفرعية أولاً."),
            [ActivityHasDependencies] = ("Remove the activity's dependencies first.", "احذف علاقات النشاط أولاً."),
            [DependencyInvalid] = ("The activity dependency is invalid.", "علاقة الأنشطة غير صالحة."),
            [DependencyDuplicate] = ("This dependency already exists.", "علاقة الأنشطة موجودة بالفعل."),
            [DependencyCycle] = ("This dependency would create a cycle.", "علاقة الأنشطة دي هتعمل دورة غير مسموح بيها."),
            [ScheduleFrozen] = ("The schedule is frozen and cannot be changed.", "الجدول الزمني مجمّد ولا يمكن تعديله."),
            [ScheduleIdentityInvalid] = ("The schedule id or project id is invalid.", "معرّف الجدول أو المشروع غير صالح."),
            [ScheduleDateRequired] = ("A valid schedule start date and data date are required.", "تاريخ بداية الجدول وتاريخ الحالة مطلوبان وصالحان."),
            [DataDateInvalid] = ("The data date must not be before the schedule start date.", "تاريخ الحالة لا يمكن أن يسبق تاريخ بداية الجدول."),
            [ActivityIdentityInvalid] = ("The activity id, schedule id or project id is invalid.", "معرّف النشاط أو الجدول أو المشروع غير صالح."),
            [ActivityWbsRequired] = ("A WBS code is required.", "كود تقسيم العمل مطلوب."),
            [ActivityCodeRequired] = ("An activity code is required.", "كود النشاط مطلوب."),
            [ActivityTypeInvalid] = ("The activity type is not supported.", "نوع النشاط غير مدعوم."),
            [ActivityDurationInvalid] = ("The activity duration is invalid.", "مدة النشاط غير صالحة."),
            [ActivityDatesInvalid] = ("The planned finish date must not precede the planned start date.", "تاريخ نهاية النشاط المخطط لا يمكن أن يسبق بدايته."),
            [ActivityQuantityInvalid] = ("The planned quantity cannot be negative.", "الكمية المخططة لا يمكن أن تكون سالبة."),
            [ActivityQuantityUnitPairRequired] = ("A planned quantity and its unit must be supplied together.", "لازم تدخل الكمية المخططة ووحدتها مع بعض."),
            [ActivityNotEditable] = ("The deleted activity cannot be edited.", "لا يمكن تعديل نشاط محذوف."),
            [ActivityParentInvalid] = ("The parent must be an existing summary activity in the same schedule.", "النشاط الأب لازم يكون نشاطاً تجميعياً موجوداً في نفس الجدول."),
            [ActivityHierarchyDepthExceeded] = ("Activity hierarchy cannot exceed four levels.", "مستويات تدرج الأنشطة لا يمكن أن تزيد عن أربعة."),
            [SummaryCannotHaveWorkPackage] = ("A summary activity cannot be assigned to a work package.", "النشاط التجميعي لا يرتبط بحزمة عمل."),
            [WorkPackageRequired] = ("A task or milestone must reference a work package.", "المهمة أو العلامة لازم ترتبط بحزمة عمل."),
            [MilestoneDurationInvalid] = ("A milestone must have zero duration.", "مدة العلامة لازم تكون صفر."),
            [SummaryDurationDerived] = ("A summary activity's duration is derived from its children.", "مدة النشاط التجميعي بتتحسب من الأنشطة الفرعية."),
            [DependencyIdentityInvalid] = ("The dependency identifiers are invalid.", "معرّفات علاقة النشاط غير صالحة."),
            [DependencyLagInvalid] = ("Dependency lag must be between -365 and 365 working days.", "فاصل العلاقة لازم يكون بين -365 و365 يوم عمل."),
            [DependencyScheduleMismatch] = ("The dependency must belong to the same schedule and project.", "علاقة النشاط لازم تكون في نفس الجدول والمشروع."),
            [SummaryDependencyInvalid] = ("Summary activities cannot be connected by dependencies.", "لا يمكن ربط الأنشطة التجميعية بعلاقات اعتماد."),
            [CalculationRunIdentityInvalid] = ("The calculation run id is invalid.", "معرّف تشغيل الحساب غير صالح."),
            [CalculationResultIncomplete] = ("The calculation did not return a result for every activity.", "نتيجة الحساب لا تشمل كل الأنشطة."),
            [DependencyInvalidInput] = ("The dependency references an invalid activity or type.", "العلاقة تشير إلى نشاط أو نوع غير صالح."),
            [SummaryChildrenInvalid] = ("The summary activity hierarchy is invalid.", "تدرج النشاط التجميعي غير صالح."),
            [SummaryChildrenRequired] = ("A summary activity must have at least one child.", "النشاط التجميعي لازم يكون له نشاط فرعي واحد على الأقل.")
        };

    public static string English(string code) => Messages.TryGetValue(code, out var message) ? message.En : code;
    public static string Arabic(string code) => Messages.TryGetValue(code, out var message) ? message.Ar : code;
}
