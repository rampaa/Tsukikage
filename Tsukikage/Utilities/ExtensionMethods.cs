using System.Diagnostics;
using System.Globalization;

namespace Tsukikage.Utilities;

internal static class ExtensionMethods
{
    public static void SafeFireAndForget(this Task task, string errorMessage)
    {
        if (task.IsCompletedSuccessfully)
        {
            return;
        }

        _ = task.ContinueWith(
            static (t, state) =>
            {
                string? message = (string?)state;
                Debug.Assert(message is not null);
                Console.Error.WriteLine($"{message}\n{t.Exception}");
            },
            errorMessage,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    public static int GetGraphemeCount(this ReadOnlySpan<char> text)
    {
        int count = 0;

        int index = 0;
        while (index < text.Length)
        {
            index += StringInfo.GetNextTextElementLength(text[index..]);
            ++count;
        }

        return count;
    }

    public static int GetGraphemeCharIndex(this ReadOnlySpan<char> text, int graphemeIndex)
    {
        int charIndex = 0;
        for (int i = 0; i < graphemeIndex; i++)
        {
            charIndex += StringInfo.GetNextTextElementLength(text[charIndex..]);
        }

        return charIndex;
    }
}
