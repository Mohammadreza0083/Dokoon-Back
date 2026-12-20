namespace Dokoon.Modules.Identity.Contracts;

public class TransactionalSmsException : Exception
{
    public TransactionalSmsException() { }
    public TransactionalSmsException(string message) : base(message) { }
    public TransactionalSmsException(string message, Exception inner) : base(message, inner) { }
}
