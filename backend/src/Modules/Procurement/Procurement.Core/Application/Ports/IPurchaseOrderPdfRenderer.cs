using Construction.Procurement.Contracts;

namespace Construction.Procurement.Core.Application.Ports;

public sealed record PurchaseOrderPdfDocument(byte[] Content, string FileName);

/// <summary>Renders the bilingual purchase-order PDF (PRC-407).</summary>
public interface IPurchaseOrderPdfRenderer
{
    PurchaseOrderPdfDocument Render(PurchaseOrderDetails order, string? language);
}
