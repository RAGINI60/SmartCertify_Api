using System;

namespace SmartCertify.Application.Exceptions;

public class AppExceptions
{

public class NotFoundException(string message) : Exception(message);   // → 404
public class ConflictException(string message) : Exception(message);   // → 409
public class BadRequestException(string message) : Exception(message); // → 400
}
