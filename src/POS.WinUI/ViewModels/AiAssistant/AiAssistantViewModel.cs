using System.Net.Http;
using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Chatbot;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Common;
using Wpf.Ui.Controls;
using Microsoft.Extensions.DependencyInjection;
using POS.Contracts.V1.AI;
using POS.WinUI.ViewModels.Cashier;
using POS.WinUI.ViewModels.Shell;
using POS.WinUI.Views.Cashier;

namespace POS.WinUI.ViewModels.AiAssistant;

public sealed partial class AiAssistantViewModel : ManagementTabViewModelBase
{
    private readonly AiAssistantApiClient _apiClient;
    private readonly AiChatHistoryStore _historyStore;
    private AiChatHistory _history = AiChatHistory.Empty();
    private AiChatScope? _scope;
    private CancellationTokenSource? _request;
    private DateTimeOffset? _retryAt;
    private readonly IServiceProvider? _services;
    public ObservableCollection<AiOrderProposalViewModel> OrderProposals { get; } = new();

    public override string TabId => "AiAssistant";
    public override string Title => Loc["ai.title"];
    public override string Subtitle => Loc["ai.subtitle"];
    public override SymbolRegular Icon => SymbolRegular.Chat24;

    public ObservableCollection<AiChatMessageItem> Messages { get; } = new();

    [ObservableProperty]
    private string _messageDraft = string.Empty;

    [ObservableProperty]
    private bool _isSending;

    [ObservableProperty]
    private bool _isChatOpen;

    [ObservableProperty]
    private string _statusMessage = "";

    public bool CanSend => !IsSending && !string.IsNullOrWhiteSpace(MessageDraft);

    public AiAssistantViewModel(AiAssistantApiClient apiClient, SessionService sessionService, AiChatHistoryStore historyStore, IServiceProvider? services = null)
        : base(sessionService)
    {
        _apiClient = apiClient;
        _services = services;
        _historyStore = historyStore;
        SessionService.SessionChanged += RestoreConversation;
        RestoreConversation();
    }

    partial void OnMessageDraftChanged(string value) => SendMessageCommand.NotifyCanExecuteChanged();

    partial void OnIsSendingChanged(bool value) => SendMessageCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendMessageAsync()
    {
        if (!CanSend || ShowRateLimitWait())
            return;

        var message = MessageDraft.Trim();
        await SendExchangeAsync(new AiChatExchange(Guid.NewGuid(), message, DateTimeOffset.UtcNow));
    }

    private async Task SendExchangeAsync(AiChatExchange exchange)
    {
        var history = _history.Exchanges
            .Where(item => item.Reply is not null)
            .SelectMany(item => new[] { CreateTurn("user", item.Prompt), CreateTurn("assistant", item.Reply!) })
            .TakeLast(6)
            .ToArray();

        MessageDraft = string.Empty;
        StatusMessage = "";
        _history.Exchanges.Add(exchange);
        AddUserMessage(exchange);
        PersistConversation();
        using var request = new CancellationTokenSource();
        _request = request;
        IsSending = true;

        try
        {
            var response = await _apiClient.AskAsync(new AskAiRequest(exchange.Prompt, history), request.Token);
            if (_request != request)
                return;

            var completed = exchange with { Reply = response.Reply, RepliedAt = response.CreatedAt, OrderProposal = response.OrderProposal };
            if (response.OrderProposal is { } proposal) AddOrderProposal(proposal);
            _history.Exchanges[^1] = completed;
            _history = _history with { Summary = null, SummarizedHistoryCount = 0 };
            AddReplyMessage(completed);
            PersistConversation();
        }
        catch (AiRateLimitException exception)
        {
            if (_request == request)
            {
                _retryAt = exception.RetryAt;
                AddErrorMessage(GetRateLimitMessage(), exchange);
            }
        }
        catch (Exception exception)
        {
            if (_request == request)
                AddErrorMessage(GetFriendlyError(exception), exchange);
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
                IsSending = false;
            }
        }
    }

    private static AiChatTurnRequest CreateTurn(string role, string content)
    {
        const int apiMessageLimit = 1200;
        if (content.Length <= apiMessageLimit)
            return new(role, content);

        var length = char.IsHighSurrogate(content[apiMessageLimit - 1]) ? apiMessageLimit - 1 : apiMessageLimit;
        return new(role, content[..length]);
    }

    [RelayCommand]
    private void ClearConversation()
    {
        ClearOrderProposals();
        CancelRequest();
        _history = AiChatHistory.Empty();
        Messages.Clear();
        MessageDraft = string.Empty;
        StatusMessage = "";
        Messages.Add(new AiChatMessageItem(
            "Cuộc trò chuyện đã được làm mới. Bạn muốn hỏi gì?",
            false,
            DateTime.Now.ToString("HH:mm")));
        PersistConversation();
    }

    [RelayCommand]
    private void ToggleChat() => IsChatOpen = !IsChatOpen;

    [RelayCommand]
    private void CloseChat() => IsChatOpen = false;

    [RelayCommand]
    private async Task RetryMessageAsync(AiChatMessageItem? errorMessage)
    {
        if (IsSending || errorMessage is not { IsError: true, ExchangeId: { } id } || !Messages.Contains(errorMessage))
            return;

        if (ShowRateLimitWait())
            return;

        var exchange = _history.Exchanges.Find(item => item.Id == id && item.Reply is null);
        if (exchange is null)
            return;

        _history.Exchanges.Remove(exchange);
        Messages.Remove(errorMessage);
        Messages.Remove(Messages.Single(item => item.IsUser && item.ExchangeId == id));
        await SendExchangeAsync(exchange);
    }

    protected override void OnStoreChanged(string storeId, string? storeName)
    {
        if (GetScope() != _scope)
            RestoreConversation();
    }

    private AiChatScope? GetScope() =>
        SessionService.IsLoggedIn && Guid.TryParse(SessionService.EmployeeId, out var employeeId) &&
        employeeId != Guid.Empty && Guid.TryParse(SessionService.EffectiveStoreId, out var storeId) && storeId != Guid.Empty
            ? new AiChatScope(employeeId, storeId) : null;

    private void RestoreConversation()
    {
        ClearOrderProposals();
        CancelRequest();
        _retryAt = null;
        _scope = GetScope();
        _history = AiChatHistory.Empty();
        IsChatOpen = false;
        MessageDraft = string.Empty;
        StatusMessage = "";
        Messages.Clear();
        AddWelcomeMessage();

        if (_scope is not { } scope)
            return;

        try
        {
            _history = _historyStore.Load(scope);
            foreach (var exchange in _history.Exchanges)
            {
                if (exchange.OrderProposal is { } proposal) AddOrderProposal(proposal);
                AddUserMessage(exchange);
                if (exchange.Reply is not null)
                    AddReplyMessage(exchange);
                else
                    AddErrorMessage("Yêu cầu chưa có phản hồi. Bạn có thể thử lại.", exchange);
            }
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            StatusMessage = "Không thể mở lịch sử hội thoại đã lưu trên máy này.";
        }
    }

    private void CancelRequest()
    {
        var previous = _request;
        _request = null;
        previous?.Cancel();
        IsSending = false;
    }

    private void ClearOrderProposals()
    {
        foreach (var card in OrderProposals) card.Invalidate();
        OrderProposals.Clear();
    }
    private void AddOrderProposal(AiOrderProposalResponse proposal)
    {
        if (_services is null) return;
        PosCashierMainViewModel? ActiveCashier() =>
            (_services.GetRequiredService<MainWindowViewModel>().CurrentView as PosCashierMainView)?.DataContext as PosCashierMainViewModel;
        AiOrderProposalViewModel? card = null;
        card = new AiOrderProposalViewModel(proposal,
            _services.GetRequiredService<AiOrderProposalApiClient>(),
            () => ActiveCashier() is not { } cashier ||
                (!cashier.IsProcessingCheckout && !cashier.IsPaymentModalOpen && !cashier.HasSavedSePayOrder &&
                 (cashier.CartItems.Count == 0 || cashier.CurrentDraftOrderId == card?.Proposal.CommittedOrderId)),
            order =>
            {
                var cashier = ActiveCashier();
                if (cashier is null)
                {
                    _services.GetRequiredService<INavigationService>().NavigateTo<PosCashierMainView>();
                    cashier = ActiveCashier() ?? throw new InvalidOperationException("Không thể mở màn hình bán hàng.");
                }
                cashier.LoadDraftOrder(order);
                IsChatOpen = false;
            });
        OrderProposals.Add(card);
    }

    private void PersistConversation()
    {
        if (_scope is not { } scope)
            return;

        try
        {
            _historyStore.Save(scope, _history);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            StatusMessage = "Không thể lưu lịch sử hội thoại trên máy này.";
        }
    }

    private static bool IsStorageException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or CryptographicException or JsonException;

    private void AddWelcomeMessage()
    {
        Messages.Add(new AiChatMessageItem(
            "Xin chào! Theo quyền đăng nhập, tôi có thể tra cứu sản phẩm, tồn kho, đơn hàng, hóa đơn, " +
            "khách hàng, điểm tích lũy, ca làm việc và báo cáo của chi nhánh hiện tại. " +
            "Bạn có thể hỏi cách dùng POS, xem khuyến mãi, kiểm tra voucher hoặc tính thử khoản giảm trên đơn có sẵn.",
            false,
            DateTime.Now.ToString("HH:mm")));
    }

    private void AddUserMessage(AiChatExchange exchange) =>
        Messages.Add(new AiChatMessageItem(exchange.Prompt, true, TimeLabel(exchange.SentAt), ExchangeId: exchange.Id));

    private void AddReplyMessage(AiChatExchange exchange) =>
        Messages.Add(new AiChatMessageItem(exchange.Reply!, false,
            TimeLabel(exchange.RepliedAt ?? exchange.SentAt), ExchangeId: exchange.Id,
            OrderProposal: exchange.OrderProposal is { } proposal
                ? OrderProposals.FirstOrDefault(card => card.Proposal.Id == proposal.Id) : null));

    private static string TimeLabel(DateTimeOffset timestamp) => timestamp.ToLocalTime().ToString("HH:mm");

    private void AddErrorMessage(string content, AiChatExchange exchange) =>
        Messages.Add(new AiChatMessageItem(
            content,
            IsUser: false,
            DateTime.Now.ToString("HH:mm"),
            IsError: true,
            ExchangeId: exchange.Id));

    private bool ShowRateLimitWait()
    {
        if (_retryAt is not { } retryAt || retryAt <= DateTimeOffset.UtcNow)
            return false;

        StatusMessage = GetRateLimitMessage();
        return true;
    }

    private string GetRateLimitMessage()
    {
        const string limited = "Trợ lý AI đang bị giới hạn lượt sử dụng.";
        if (_retryAt is { } retryAt && retryAt > DateTimeOffset.UtcNow)
        {
            var seconds = Math.Ceiling((retryAt - DateTimeOffset.UtcNow).TotalSeconds);
            return $"{limited} Vui lòng thử lại sau {seconds:0} giây.";
        }

        return $"{limited} Vui lòng thử lại sau.";
    }

    private static string GetFriendlyError(Exception exception) => exception switch
    {
        TaskCanceledException => "Yêu cầu phản hồi quá lâu. Vui lòng kiểm tra kết nối rồi thử lại.",
        HttpRequestException => "Không kết nối được tới máy chủ. Vui lòng kiểm tra mạng rồi thử lại.",
        InvalidOperationException when !string.IsNullOrWhiteSpace(exception.Message) => exception.Message,
        _ => "Trợ lý AI chưa phản hồi được. Vui lòng thử lại sau."
    };

    public override void Dispose()
    {
        ClearOrderProposals();
        SessionService.SessionChanged -= RestoreConversation;
        CancelRequest();
        base.Dispose();
    }
}
