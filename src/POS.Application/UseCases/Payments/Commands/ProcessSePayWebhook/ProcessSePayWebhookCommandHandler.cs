using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Payments;
using POS.Application.UseCases.Payments.DTOs;
using POS.Domain.Common;
namespace POS.Application.UseCases.Payments.Commands.ProcessSePayWebhook;
public sealed class ProcessSePayWebhookCommandHandler(ISePayInbox inbox) : ICommandHandler<ProcessSePayWebhookCommand, WebhookAckDto>
{
    public Task<Result<WebhookAckDto>> Handle(ProcessSePayWebhookCommand command, CancellationToken ct) =>
        inbox.ReceiveAsync(new(SePay: command.Payload, RawBody: command.RawBody, Signature: command.Signature, Timestamp: command.Timestamp), ct);
}
