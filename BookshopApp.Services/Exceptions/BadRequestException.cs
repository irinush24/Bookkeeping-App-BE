namespace BookshopApp.Services.Exceptions;

// The input can't be used (unknown genre id, a name with no letters, ...); mapped to 400 by the API.
public class BadRequestException(string message) : Exception(message);
