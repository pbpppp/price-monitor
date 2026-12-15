namespace PriceMonitor.Services;

public class CollectionLock
{
    public SemaphoreSlim Semaphore { get; } = new(1, 1);
}
