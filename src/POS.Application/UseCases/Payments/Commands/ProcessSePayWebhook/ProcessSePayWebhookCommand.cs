using POS.Application.Abstractions.Messaging;
using POS.Application.UseCases.Payments.DTOs;

namespace POS.Application.UseCases.Payments.Commands.ProcessSePayWebhook;

public record ProcessSePayWebhookCommand(SePayWebhookDto Payload, byte[] RawBody, string? Signature, string? Timestamp)
    : ICommand<WebhookAckDto>;
