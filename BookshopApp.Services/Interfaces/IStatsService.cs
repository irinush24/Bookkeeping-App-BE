using BookshopApp.Services.Models;

namespace BookshopApp.Services.Interfaces;

public interface IStatsService
{
    // Period defaults to the last 30 days ending today (UTC); BadRequestException when from is after to.
    Task<DashboardModel> GetDashboardAsync(DateOnly? from, DateOnly? to);
}
