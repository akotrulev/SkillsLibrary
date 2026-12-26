namespace Samples.Patterns;

public sealed class RefundPaymentHandler(IPaymentGateway gateway, TimeProvider clock)
    : ICommandHandler<RefundPayment, RefundResult>
{
    private static readonly TimeSpan Window = TimeSpan.FromDays(30);

    public async Task<RefundResult> HandleAsync(RefundPayment command, CancellationToken ct)
    {
        if (clock.GetUtcNow() - command.PaidAt > Window) return RefundResult.WindowClosed;

        await gateway.RefundAsync(command.PaymentId, command.AmountMinor, ct);
        return RefundResult.Refunded;
    }
}
