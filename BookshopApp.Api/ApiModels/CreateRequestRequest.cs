using System.ComponentModel.DataAnnotations;
using BookshopApp.Repository.Entities;

namespace Bookshop_App_BE.ApiModels;

// Nullable so a missing field is a 400 instead of silently becoming book 0 / Borrow.
// Quantity: copies to buy, 1-10, default 1; Borrow is always one copy.
public record CreateRequestRequest([Required] int? BookId, [Required] RequestType? Type, [Range(1, 10)] int? Quantity);
