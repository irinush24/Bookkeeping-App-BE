using System.ComponentModel.DataAnnotations;

namespace Bookshop_App_BE.ApiModels;

// PurchaseId is the id of the approved Buy request. Nullable so a missing id is a 400.
public record CreateRefundRequest([Required] int? PurchaseId, [MaxLength(500)] string? Reason);
