using System.Net;

namespace PlanejadorCompras.Application.Exceptions;

/// <summary>
/// A commit lost a race: another operation changed the same record after it was read. Raised by
/// the unit of work so use cases can react to it without depending on the persistence library.
/// </summary>
public sealed class ConcurrencyConflictException : AppException
{
    public ConcurrencyConflictException(Exception? innerException = null)
        : base(
            "O registro foi alterado por outra operação. Atualize a página e tente novamente.",
            HttpStatusCode.Conflict,
            "concurrency_conflict",
            innerException)
    {
    }
}
