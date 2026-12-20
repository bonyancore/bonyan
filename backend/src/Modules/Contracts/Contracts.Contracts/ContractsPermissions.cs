namespace Construction.Contracts.Contracts;

/// <summary>
/// Contracts module permissions (Spec 09 §10) scoped to CON-101 (client contracts &amp; BOQ).
/// </summary>
public static class ContractsPermissions
{
    public const string AmountsView = "contracts.amounts.view";

    public const string ContractView = "contracts.contract.view";
    public const string ContractCreate = "contracts.contract.create";
    public const string ContractUpdate = "contracts.contract.update";
    public const string ContractSign = "contracts.contract.sign";
    public const string ContractAmend = "contracts.contract.amend";
    public const string ContractTerminate = "contracts.contract.terminate";

    public const string BoqView = "contracts.boq.view";
    public const string BoqManage = "contracts.boq.manage";
    public const string BoqImport = "contracts.boq.import";

    public const string MeasurementView = "contracts.measurement.view";
    public const string MeasurementEdit = "contracts.measurement.edit";
    public const string MeasurementVerify = "contracts.measurement.verify";
    public const string MeasurementCorrect = "contracts.measurement.correct";

    public const string PaymentApplicationView = "contracts.payment_application.view";
    public const string PaymentApplicationCreate = "contracts.payment_application.create";
    public const string PaymentApplicationUpdate = "contracts.payment_application.update";
    public const string PaymentApplicationReview = "contracts.payment_application.review";
    public const string PaymentApplicationSubmit = "contracts.payment_application.submit";
    public const string PaymentApplicationRecordCertification = "contracts.payment_application.record_certification";
    public const string PaymentApplicationSkipSequence = "contracts.payment_application.skip_sequence";

    public const string RetentionView = "contracts.retention.view";
    public const string RetentionRequestRelease = "contracts.retention.request_release";
    public const string RetentionApproveRelease = "contracts.retention.approve_release";

    public const string GuaranteeView = "contracts.guarantee.view";
    public const string GuaranteeManage = "contracts.guarantee.manage";

    public const string VariationView = "contracts.variation.view";
    public const string VariationManage = "contracts.variation.manage";
    public const string VariationApprove = "contracts.variation.approve";
}
