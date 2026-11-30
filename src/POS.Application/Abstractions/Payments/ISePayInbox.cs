using POS.Application.UseCases.Payments.DTOs;
using POS.Domain.Common;
namespace POS.Application.Abstractions.Payments;
public interface ISePayInbox
{
    Task<Result<WebhookAckDto>> ReceiveAsync(WebhookEnvelopeDto envelope, CancellationToken ct);
}
