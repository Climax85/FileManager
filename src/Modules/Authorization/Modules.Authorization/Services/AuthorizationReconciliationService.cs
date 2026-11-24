using FSH.Framework.Eventing.Abstractions;
using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Data;
using FSH.Modules.Authorization.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FSH.Modules.Authorization.Services;

public sealed class AuthorizationReconciliationService(
    AuthorizationDbContext db,
    IRelationshipWriter writer,
    IEventBus eventBus,
    IEventSerializer serializer,
    TimeProvider timeProvider)
{
    public async ValueTask<int> ReconcileAsync(CancellationToken cancellationToken = default)
    {
        int repaired = 0;
        var deadLetters = await db.OutboxMessages.IgnoreQueryFilters()
            .Where(x => !x.ProcessedOnUtc.HasValue && x.IsDead)
            .Take(100)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var message in deadLetters)
        {
            var @event = serializer.Deserialize(message.Payload, message.Type);
            if (@event is null) continue;
            await eventBus.PublishAsync(@event, cancellationToken).ConfigureAwait(false);
            message.ProcessedOnUtc = timeProvider.GetUtcNow().UtcDateTime;
            message.IsDead = false;
            repaired++;
        }

        List<ResourceGrant> grants = await db.ResourceGrants.IgnoreQueryFilters()
            .Where(x => x.Status == ResourceGrantStatus.Pending
                || x.Status == ResourceGrantStatus.Active
                || x.Status == ResourceGrantStatus.RevocationPending)
            .Take(100)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (ResourceGrant grant in grants)
        {
            bool revocation = grant.Status == ResourceGrantStatus.RevocationPending;
            RelationshipMutation mutation = revocation ? grant.RevocationMutation() : grant.GrantMutation();
            RelationshipConfirmation confirmation = await writer.WriteAsync(
                grant.OperationId, [mutation], cancellationToken).ConfigureAwait(false);
            if (revocation)
            {
                grant.MarkRevoked(confirmation.WrittenAt.Value, timeProvider.GetUtcNow());
            }
            else if (grant.Status == ResourceGrantStatus.Pending)
            {
                grant.MarkConfirmed(confirmation.WrittenAt.Value, timeProvider.GetUtcNow());
            }
            repaired++;
        }
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return repaired;
    }
}

public sealed partial class AuthorizationReconciliationWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<AuthorizationReconciliationWorker> logger) : BackgroundService
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recurring worker must survive provider failures and retry with access denied.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                int repaired = await scope.ServiceProvider.GetRequiredService<AuthorizationReconciliationService>()
                    .ReconcileAsync(stoppingToken).ConfigureAwait(false);
                if (repaired > 0) LogRepaired(repaired);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                LogFailure(exception);
            }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconciled {Count} authorization projections.")]
    private partial void LogRepaired(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Authorization reconciliation failed; pending access remains fail closed.")]
    private partial void LogFailure(Exception exception);
}
