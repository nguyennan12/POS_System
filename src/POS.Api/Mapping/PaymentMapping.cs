using POS.Application.UseCases.Payments.Commands.GenerateQrPayment;
using POS.Application.UseCases.Payments.Commands.ProcessMomoWebhook;
using POS.Application.UseCases.Payments.Commands.ProcessSePayWebhook;
using POS.Application.UseCases.Payments.DTOs;
using POS.Contracts.V1.Payments;

namespace POS.Api.Mappings;

public static class PaymentMapping
{
    public static GenerateQrPaymentCommand ToCommand(this GenerateQrPaymentRequest request) => new(request.OrderId, request.Method, request.Amount);

    public static ProcessMomoWebhookCommand ToCommand(this MomoWebhookRequest r) => new(new(
        r.PartnerCode, r.OrderId, r.RequestId, r.Amount, r.OrderInfo, r.OrderType, r.TransId,
        r.ResultCode, r.Message, r.PayType, r.ResponseTime, r.ExtraData, r.Signature));

    public static ProcessSePayWebhookCommand ToCommand(this SePayWebhookRequest r, byte[] rawBody, string? signature, string? timestamp) =>
        new(new(r.Id, r.Gateway, r.TransactionDate, r.AccountNumber, r.SubAccount, r.Code, r.Content,
            r.TransferType, r.Description, r.TransferAmount, r.Accumulated, r.ReferenceCode), rawBody, signature, timestamp);

    public static QrPaymentResponse ToResponse(this QrPaymentDto dto) => new(dto.PaymentId, dto.OrderId,
        dto.Method, dto.Amount, dto.QrCodeData, dto.DeepLink, dto.ExpiresAt, dto.BankCode, dto.AccountNo, dto.AccountName, dto.TransferContent, dto.Mode);

    public static PaymentStatusResponse ToResponse(this PaymentStatusDto dto) => new(dto.PaymentId,
        dto.OrderId, dto.Method, dto.Amount, dto.Status, dto.TransactionRef, dto.PaidAt);
}
