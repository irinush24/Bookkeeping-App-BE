using System.ComponentModel.DataAnnotations;

namespace Bookshop_App_BE.ApiModels;

public record GoogleDesktopAuthRequest(
    [Required] string Code,
    [Required] string CodeVerifier,
    [Required] string RedirectUri);
