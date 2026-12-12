using System.ComponentModel.DataAnnotations;
using BookshopApp.Repository.Entities;

namespace Bookshop_App_BE.ApiModels;

// Nullable so a missing field is a 400 instead of silently becoming book 0 / Borrow.
public record CreateRequestRequest([Required] int? BookId, [Required] RequestType? Type);
