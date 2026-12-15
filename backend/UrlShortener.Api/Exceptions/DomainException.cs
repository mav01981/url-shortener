namespace UrlShortener.Api.Exceptions;

/// <summary>
/// Something the caller sent that we won't accept. Mapped to a 400 by GlobalExceptionMiddleware,
/// so throwing this asserts "the request was wrong" — never use it for a server-side fault, and
/// remember the message is returned to the client.
/// </summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>The alias is not a legal alias.</summary>
public sealed class InvalidAliasException(string message) : DomainException(message);

/// <summary>The requested alias is already in use.</summary>
public sealed class AliasAlreadyTakenException(string alias): DomainException($"The alias '{alias}' is already taken.");
