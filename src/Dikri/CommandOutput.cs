using System.Text;

namespace ListAgent;

// Keep the ending of long command output: compilers and test runners often
// write their final summary there. The visible terminal still streams separately.
internal sealed class CommandOutput
{
    const int Capacity = 16_000;
    const int HeadLimit = 8_000;
    const string Omission = "\n[… часть вывода пропущена …]\n";
    static readonly int TailLimit = Capacity - HeadLimit - Omission.Length;
    readonly StringBuilder head = new();
    readonly StringBuilder tail = new();
    readonly bool keepTail;
    public bool Truncated { get; private set; }

    public CommandOutput(bool keepTail) => this.keepTail = keepTail;

    public void Append(ReadOnlySpan<char> value)
    {
        if (!keepTail)
        {
            int take = Math.Min(value.Length, Capacity - head.Length);
            head.Append(value[..take]);
            Truncated |= take != value.Length;
            return;
        }

        int prefix = Math.Min(value.Length, HeadLimit - head.Length);
        head.Append(value[..prefix]);
        value = value[prefix..];
        if (value.IsEmpty) return;
        if (!Truncated && tail.Length + value.Length <= Capacity - HeadLimit)
        {
            tail.Append(value);
            return;
        }

        Truncated = true;
        if (value.Length >= TailLimit)
        {
            tail.Clear();
            tail.Append(value[^TailLimit..]);
        }
        else
        {
            int drop = tail.Length + value.Length - TailLimit;
            if (drop > 0) tail.Remove(0, drop);
            tail.Append(value);
        }
    }

    public override string ToString() => head.ToString() + (Truncated && keepTail ? Omission : "") + tail;
}
