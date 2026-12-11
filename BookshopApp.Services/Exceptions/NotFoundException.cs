namespace BookshopApp.Services.Exceptions;

// Mapped to 404 by the API.
public class NotFoundException(string message) : Exception(message);
