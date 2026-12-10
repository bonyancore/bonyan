namespace Construction.Procurement.Contracts;

public static class ProcurementErrorCodes
{
    public const string WorkPackageProjectMismatch = "procurement.work_package_project_mismatch";
    public const string SupplierNotFound = "procurement.supplier_not_found";
    public const string SupplierPartyIdentityInvalid = "procurement.supplier_party_identity_invalid";
    public const string SupplierProfileValuesInvalid = "procurement.supplier_profile_values_invalid";
    public const string SupplierPaymentTermsCodeInvalid = "procurement.supplier_payment_terms_code_invalid";
    public const string SupplierPartyNotActive = "procurement.supplier_party_not_active";
    public const string SupplierStatusInvalidTransition = "procurement.supplier_status_invalid_transition";
    public const string SupplierStatusReasonRequired = "procurement.supplier_status_reason_required";
    public const string SupplierCoreBlockScopeInvalid = "procurement.supplier_core_block_scope_invalid";
    public const string SupplierStatusInvalid = "procurement.supplier_status_invalid";
}
