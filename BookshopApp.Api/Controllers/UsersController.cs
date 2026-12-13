using Bookshop_App_BE.ApiModels;
using Bookshop_App_BE.Auth;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = "Admin")]
public class UsersController(IUserService userService) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<UserModel>> Search([FromQuery] string? search) => userService.SearchAsync(search);

    // The change applies on the user's next request (see UserPrincipal.ValidateAsync).
    [HttpPut("{id:int}/role")]
    public Task<UserModel> ChangeRole(int id, [FromBody] ChangeRoleRequest request) =>
        userService.ChangeRoleAsync(User.GetUserId(), id, request.Role!.Value);
}
