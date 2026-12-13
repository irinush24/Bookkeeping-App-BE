using System.ComponentModel.DataAnnotations;
using BookshopApp.Repository.Entities;

namespace Bookshop_App_BE.ApiModels;

// Nullable so a missing role is a 400 instead of silently meaning Customer.
public record ChangeRoleRequest([Required] UserRole? Role);
