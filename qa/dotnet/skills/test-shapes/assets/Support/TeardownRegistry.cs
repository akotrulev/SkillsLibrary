namespace Example.ApiTests.Support;

public sealed class TeardownRegistry
{
    private readonly List<Func<Task>> _deletions = [];

    public void Register(Func<Task> deletion) => _deletions.Add(deletion);

    public async Task RunAsync()
    {
        Func<Task>[] deletions = [.. _deletions];
        _deletions.Clear();
        await Task.WhenAll(deletions.Select(deletion => deletion()));
    }
}
