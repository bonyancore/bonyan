namespace Construction.Core.Core.Domain.Parties;

public enum PartyStatus
{ PendingReview, Active, Blocked, Inactive, Merged }

public enum PartyKind
{ Company, IndividualBusiness }

// NOTE: the plan names this enum `PartyRole`, which collides with the `PartyRole` entity declared in the
// same namespace (CS0101). The enum is therefore `PartyRoleType`; the wire values are unchanged.
public enum PartyRoleType
{ Supplier, Subcontractor, Client, Bank, Consultant }

public enum QualificationStatus
{ NotRequired, Pending, Approved, Conditional, Expired }

public enum BlockScope
{ NewOrders, All }

public enum BlockReasonCode
{ PoorPerformance, Legal, FraudSuspected, DocumentsExpired, ClientRequest, Other }

public enum IdentifierType
{ TaxRegistration, CommercialRegister, TaxCard, VatRegistration,
  SocialInsurance, ContractorUnion, Other }

public enum ContactType
{ Commercial, Technical, Accounts, Legal, Site, Management }

// 107-B
public enum BankAccountStatus { PendingVerification, Verified, Rejected, Inactive }
public enum VerificationMethod { CallBack, BankLetter, Document, PortalConfirmation }

// 107-C
public enum DuplicateMatchType { TaxId, NameExact, NameSimilar, Phone, Iban }
public enum DuplicateCandidateStatus { Open, Dismissed, Merged }

public static class PartyEnumExtensions
{
    public static string ToDbValue(this PartyStatus v) => v switch {
        PartyStatus.PendingReview => "pending_review",
        PartyStatus.Active        => "active",
        PartyStatus.Blocked       => "blocked",
        PartyStatus.Inactive      => "inactive",
        PartyStatus.Merged        => "merged",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static PartyStatus ParsePartyStatus(string v) => v switch {
        "pending_review" => PartyStatus.PendingReview,
        "active" => PartyStatus.Active,
        "blocked" => PartyStatus.Blocked,
        "inactive" => PartyStatus.Inactive,
        "merged" => PartyStatus.Merged,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown PartyStatus: {v}")
    };

    public static string ToDbValue(this PartyKind v) => v switch {
        PartyKind.Company            => "company",
        PartyKind.IndividualBusiness => "individual_business",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static PartyKind ParsePartyKind(string v) => v switch {
        "company" => PartyKind.Company,
        "individual_business" => PartyKind.IndividualBusiness,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown PartyKind: {v}")
    };

    public static string ToDbValue(this PartyRoleType v) => v switch {
        PartyRoleType.Supplier      => "supplier",
        PartyRoleType.Subcontractor => "subcontractor",
        PartyRoleType.Client        => "client",
        PartyRoleType.Bank          => "bank",
        PartyRoleType.Consultant    => "consultant",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static PartyRoleType ParsePartyRole(string v) => v switch {
        "supplier" => PartyRoleType.Supplier,
        "subcontractor" => PartyRoleType.Subcontractor,
        "client" => PartyRoleType.Client,
        "bank" => PartyRoleType.Bank,
        "consultant" => PartyRoleType.Consultant,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown PartyRole: {v}")
    };

    public static string ToDbValue(this QualificationStatus v) => v switch {
        QualificationStatus.NotRequired => "not_required",
        QualificationStatus.Pending     => "pending",
        QualificationStatus.Approved    => "approved",
        QualificationStatus.Conditional => "conditional",
        QualificationStatus.Expired     => "expired",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static QualificationStatus ParseQualificationStatus(string v) => v switch {
        "not_required" => QualificationStatus.NotRequired,
        "pending" => QualificationStatus.Pending,
        "approved" => QualificationStatus.Approved,
        "conditional" => QualificationStatus.Conditional,
        "expired" => QualificationStatus.Expired,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown QualificationStatus: {v}")
    };

    public static string ToDbValue(this BlockScope v) => v switch {
        BlockScope.NewOrders => "new_orders",
        BlockScope.All       => "all",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static BlockScope ParseBlockScope(string v) => v switch {
        "new_orders" => BlockScope.NewOrders,
        "all" => BlockScope.All,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown BlockScope: {v}")
    };

    public static string ToDbValue(this BlockReasonCode v) => v switch {
        BlockReasonCode.PoorPerformance  => "poor_performance",
        BlockReasonCode.Legal            => "legal",
        BlockReasonCode.FraudSuspected   => "fraud_suspected",
        BlockReasonCode.DocumentsExpired => "documents_expired",
        BlockReasonCode.ClientRequest    => "client_request",
        BlockReasonCode.Other            => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static BlockReasonCode ParseBlockReasonCode(string v) => v switch {
        "poor_performance" => BlockReasonCode.PoorPerformance,
        "legal" => BlockReasonCode.Legal,
        "fraud_suspected" => BlockReasonCode.FraudSuspected,
        "documents_expired" => BlockReasonCode.DocumentsExpired,
        "client_request" => BlockReasonCode.ClientRequest,
        "other" => BlockReasonCode.Other,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown BlockReasonCode: {v}")
    };

    public static string ToDbValue(this IdentifierType v) => v switch {
        IdentifierType.TaxRegistration    => "tax_registration",
        IdentifierType.CommercialRegister => "commercial_register",
        IdentifierType.TaxCard            => "tax_card",
        IdentifierType.VatRegistration    => "vat_registration",
        IdentifierType.SocialInsurance    => "social_insurance",
        IdentifierType.ContractorUnion    => "contractor_union",
        IdentifierType.Other              => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static IdentifierType ParseIdentifierType(string v) => v switch {
        "tax_registration" => IdentifierType.TaxRegistration,
        "commercial_register" => IdentifierType.CommercialRegister,
        "tax_card" => IdentifierType.TaxCard,
        "vat_registration" => IdentifierType.VatRegistration,
        "social_insurance" => IdentifierType.SocialInsurance,
        "contractor_union" => IdentifierType.ContractorUnion,
        "other" => IdentifierType.Other,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown IdentifierType: {v}")
    };

    public static string ToDbValue(this ContactType v) => v switch {
        ContactType.Commercial => "commercial",
        ContactType.Technical  => "technical",
        ContactType.Accounts   => "accounts",
        ContactType.Legal      => "legal",
        ContactType.Site       => "site",
        ContactType.Management => "management",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static ContactType ParseContactType(string v) => v switch {
        "commercial" => ContactType.Commercial,
        "technical" => ContactType.Technical,
        "accounts" => ContactType.Accounts,
        "legal" => ContactType.Legal,
        "site" => ContactType.Site,
        "management" => ContactType.Management,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown ContactType: {v}")
    };

    public static string ToDbValue(this BankAccountStatus v) => v switch {
        BankAccountStatus.PendingVerification => "pending_verification",
        BankAccountStatus.Verified            => "verified",
        BankAccountStatus.Rejected            => "rejected",
        BankAccountStatus.Inactive            => "inactive",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static BankAccountStatus ParseBankAccountStatus(string v) => v switch {
        "pending_verification" => BankAccountStatus.PendingVerification,
        "verified" => BankAccountStatus.Verified,
        "rejected" => BankAccountStatus.Rejected,
        "inactive" => BankAccountStatus.Inactive,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown BankAccountStatus: {v}")
    };

    public static string ToDbValue(this VerificationMethod v) => v switch {
        VerificationMethod.CallBack           => "call_back",
        VerificationMethod.BankLetter         => "bank_letter",
        VerificationMethod.Document           => "document",
        VerificationMethod.PortalConfirmation => "portal_confirmation",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static VerificationMethod ParseVerificationMethod(string v) => v switch {
        "call_back" => VerificationMethod.CallBack,
        "bank_letter" => VerificationMethod.BankLetter,
        "document" => VerificationMethod.Document,
        "portal_confirmation" => VerificationMethod.PortalConfirmation,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown VerificationMethod: {v}")
    };

    public static string ToDbValue(this DuplicateMatchType v) => v switch {
        DuplicateMatchType.TaxId       => "tax_id",
        DuplicateMatchType.NameExact   => "name_exact",
        DuplicateMatchType.NameSimilar => "name_similar",
        DuplicateMatchType.Phone       => "phone",
        DuplicateMatchType.Iban        => "iban",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static DuplicateMatchType ParseDuplicateMatchType(string v) => v switch {
        "tax_id" => DuplicateMatchType.TaxId,
        "name_exact" => DuplicateMatchType.NameExact,
        "name_similar" => DuplicateMatchType.NameSimilar,
        "phone" => DuplicateMatchType.Phone,
        "iban" => DuplicateMatchType.Iban,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown DuplicateMatchType: {v}")
    };

    public static string ToDbValue(this DuplicateCandidateStatus v) => v switch {
        DuplicateCandidateStatus.Open      => "open",
        DuplicateCandidateStatus.Dismissed => "dismissed",
        DuplicateCandidateStatus.Merged    => "merged",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, null)
    };
    public static DuplicateCandidateStatus ParseDuplicateCandidateStatus(string v) => v switch {
        "open" => DuplicateCandidateStatus.Open,
        "dismissed" => DuplicateCandidateStatus.Dismissed,
        "merged" => DuplicateCandidateStatus.Merged,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown DuplicateCandidateStatus: {v}")
    };
}
