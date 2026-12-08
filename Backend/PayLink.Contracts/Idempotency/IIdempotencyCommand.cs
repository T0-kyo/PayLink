namespace PayLink.Contracts.Idempotency;

public interface IIdempotentCommand
{
    string IdempotencyKey { get; }
}