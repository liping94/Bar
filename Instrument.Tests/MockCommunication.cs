using Instrument.Interfaces;

namespace Instrument.Tests;

public sealed class MockCommunication : ICommunication
{
    private readonly Queue<string> _responses = new();

    public bool IsConnected { get; private set; }

    public bool FailOpen { get; set; }

    public int OpenCount { get; private set; }

    public int CloseCount { get; private set; }

    public int DisposeCount { get; private set; }

    public int ReadFailuresRemaining { get; set; }

    public List<string> Commands { get; } = new();

    public void EnqueueResponse(string response) => _responses.Enqueue(response);

    public void Open()
    {
        OpenCount++;
        if (FailOpen)
            throw new InvalidOperationException("Simulated open failure.");

        IsConnected = true;
    }

    public void Close()
    {
        CloseCount++;
        IsConnected = false;
    }

    public void Write(string command)
    {
        EnsureConnected();
        Commands.Add(command);
    }

    public string Read()
    {
        EnsureConnected();

        if (ReadFailuresRemaining > 0)
        {
            ReadFailuresRemaining--;
            throw new InvalidOperationException("Simulated read failure.");
        }

        if (_responses.Count == 0)
            throw new InvalidOperationException("No queued response.");

        return _responses.Dequeue();
    }

    public string Query(string command)
    {
        Write(command);
        return Read();
    }

    public void Dispose()
    {
        DisposeCount++;
        Close();
    }

    private void EnsureConnected()
    {
        if (!IsConnected)
            throw new InvalidOperationException("Mock communication is not open.");
    }
}
