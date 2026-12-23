using RussiaBasketBot.Services;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Polling;
using Telegram.Bot.Types.Enums;

namespace RussiaBasketBot;

public class BackgroundWorker(ILogger<BackgroundWorker> logger, MongoDbContext db, ParserService parserService, ITelegramBotClient botClient, TelegramBotHandler updateHandler) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await InitializeTelegramAsync(stoppingToken);

            var receiverOptions = new ReceiverOptions
            {
                DropPendingUpdates = true,
                AllowedUpdates = [UpdateType.Message, UpdateType.CallbackQuery]
            };

            await botClient.ReceiveAsync(updateHandler, receiverOptions, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error starting bot");
            throw;
        }
    }

    private async Task InitializeTelegramAsync(CancellationToken stoppingToken)
    {
        var retryDelay = TimeSpan.FromSeconds(15);

        while (true)
        {
            stoppingToken.ThrowIfCancellationRequested();

            try
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                attempt.CancelAfter(TimeSpan.FromSeconds(30));

                await updateHandler.RegisterBotMenu(botClient, attempt.Token);
                var me = await botClient.GetMe(attempt.Token);
                logger.LogInformation("Start receiving updates for {BotName}", me.Username ?? "My Awesome Bot");
                return;
            }
            catch (Exception ex) when (ex is OperationCanceledException
                or RequestException { InnerException: HttpRequestException or OperationCanceledException })
            {
                stoppingToken.ThrowIfCancellationRequested();
                logger.LogWarning(ex, "Telegram connection failed during startup. Retrying in {DelaySeconds} seconds", retryDelay.TotalSeconds);
            }

            await Task.Delay(retryDelay, stoppingToken);
        }
    }
}
