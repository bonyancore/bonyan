namespace Construction.Planning.Contracts;

public static class PlanningPermissions
{
    public const string ScheduleView = "planning.schedule.view";
    public const string BaselineView = "planning.baseline.view";
    public const string BaselineCreate = "planning.baseline.create";
    public const string BaselineApprove = "planning.baseline.approve";
    public const string ScheduleManage = "planning.schedule.manage";
    public const string ActivityView = "planning.activity.view";
    public const string ActivityManage = "planning.activity.manage";
    public const string DailyReportCreate = "planning.daily_report.create";
    public const string DailyReportView = "planning.daily_report.view";
    public const string DailyReportReview = "planning.daily_report.review";
    public const string SiteRequestCreate = "planning.site_request.create";
    public const string SiteRequestView = "planning.site_request.view";
    public const string SiteRequestViewAll = "planning.site_request.view_all";
    public const string SiteRequestConfirm = "planning.site_request.confirm";
    public const string ProgressCreate = "planning.progress.create";
    public const string ProgressView = "planning.progress.view";
    public const string ProgressVerify = "planning.progress.verify";
    public const string ProgressConfigManage = "planning.progress_config.manage";
}
