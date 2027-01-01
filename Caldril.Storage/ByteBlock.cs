namespace Caldril.Storage;

// All views of one ArrayBuffer keep this identity across a resize or detachment.
// A span is good only until the next operation that may run user code.
public sealed class ByteBlock
{
    private byte[]? bytes;
    // A shared block never moves. Publish only the length that agents may use.
    private volatile int visible;
    public bool Shared { get; }
    public int? Maximum { get; }
    public bool Detached => bytes == null;
    public bool Immutable { get; private set; }
    public int Length => Shared ? visible : bytes?.Length ?? 0;
    public ReadOnlySpan<byte> Bytes => bytes.AsSpan(0, Length);
    public Span<byte> Writable => Detached || Immutable ? throw new InvalidOperationException() : bytes.AsSpan(0, Length);

    public ByteBlock(int length, int? maximum = null, bool shared = false)
    {
        if (length < 0 || length > maximum) throw new ArgumentOutOfRangeException(nameof(length));
        Maximum = maximum;
        Shared = shared;
        visible = length;
        bytes = new byte[shared ? maximum ?? length : length];
    }

    public void Grow(int length)
    {
        if (!Shared || Maximum == null) throw new InvalidOperationException();
        lock (this)
        {
            if (length < visible || length > Maximum) throw new ArgumentOutOfRangeException(nameof(length));
            visible = length;
        }
    }

    public void Resize(int length)
    {
        if (Shared || Maximum == null || Detached) throw new InvalidOperationException();
        if (length < 0 || length > Maximum) throw new ArgumentOutOfRangeException(nameof(length));
        Array.Resize(ref bytes, length);
    }

    public void Detach()
    {
        if (Shared || Immutable) throw new InvalidOperationException();
        bytes = null;
    }

    public void MakeImmutable()
    {
        if (Shared || Maximum != null || Detached) throw new InvalidOperationException();
        Immutable = true;
    }

    // An omitted byte length follows the buffer, up to the last complete element.
    // Null distinguishes a view out of bounds from an empty view.
    public int? ViewLength(int start, int? length, int width)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
        if (Detached || start > Length || length > Length - start) return null;
        return length ?? (Length - start) / width * width;
    }
}
