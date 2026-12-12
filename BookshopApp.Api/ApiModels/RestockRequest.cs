using System.ComponentModel.DataAnnotations;

namespace Bookshop_App_BE.ApiModels;

public record RestockRequest([Range(1, 1000)] int Quantity);
