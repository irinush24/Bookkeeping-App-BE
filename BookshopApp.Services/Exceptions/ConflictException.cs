namespace BookshopApp.Services.Exceptions;

// A business rule was broken (out of stock, duplicate ISBN, ...); mapped to 409 by the API.
public class ConflictException(string message) : Exception(message);
