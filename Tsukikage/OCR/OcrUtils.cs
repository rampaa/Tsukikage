using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Tsukikage.Interop;
using Tsukikage.OCR.OwOCR;
using Tsukikage.OCR.Tsukikage;
using Tsukikage.Utilities;
using Tsukikage.Utilities.Bool;
using Tsukikage.Utilities.Json;
using Tsukikage.Websocket;

namespace Tsukikage.OCR;

internal static class OcrUtils
{
    public static OcrResult? OcrResult
    {
        get => Volatile.Read(ref field);
        private set
        {
            lock (s_outputDelayLock)
            {
                Volatile.Write(ref field, value);
                if (value is null)
                {
                    CancelPendingOutput();
                }
                else if (s_lastOutputText is not null)
                {
                    MouseMoveWorker.Signal();
                }
            }
        }
    }

    private static readonly LinkedList<string> s_textHookerTextBacklog = [];
    private static readonly Lock s_inputLock = new();

    private static readonly AtomicBool s_mouseWasOverWordBoundingBox = new(false);

    private static bool s_textHookerTextChanged; // = false
    private static bool s_ocrTextChanged; // = false

    private static string? s_lastOutputText;
    private static OcrResult? s_pendingOcrResult;
    private static long s_outputDelayStartedTimestamp;
    private static readonly Lock s_outputDelayLock = new();

    private static int s_ocredWindowHandle;
    private static Process? s_ocredProcess;

    private static readonly Timer s_outputDelayTimer = new(OutputDelayTimerElapsed, null, Timeout.Infinite, Timeout.Infinite);

    public static void ProcessWebSocketText(string text, bool isTextFromTextHooker)
    {
        lock (s_inputLock)
        {
            OcrResult? ocrResult;
            LinkedListNode<string>? textHookerTextNode;
            if (!isTextFromTextHooker)
            {
                ocrResult = text.Length is not 0
                    ? GetOcrResultFromJson(text)
                    : null;

                if (ocrResult is null)
                {
                    HandleOcredWindowProcessExit();
                }
                else
                {
                    OcrResult = ocrResult;
                    if (ConfigManager.SendOcrLinesOnReceive && ConfigManager.OutputType is OutputPayload.GraphemeInfo)
                    {
                        foreach (Paragraph paragraph in ocrResult.Paragraphs)
                        {
                            foreach (Line line in paragraph.Lines)
                            {
                                GraphemeInfo graphemeInfo = new(-1, line.Text, line.WritingDirection is WritingDirection.TopToBottomRightToLeft);
                                _ = SendOutput(JsonSerializer.Serialize(graphemeInfo, OcrResultJsonContext.Default.GraphemeInfo));
                            }
                        }
                    }
                }

                textHookerTextNode = s_textHookerTextBacklog.First;
                s_ocrTextChanged = true;
            }
            else
            {
                string trimmedText = text.Trim();
                if (trimmedText.Length > 0)
                {
                    string normalizedTextHookerText = trimmedText.IsNormalized(NormalizationForm.FormC)
                        ? trimmedText
                        : trimmedText.Normalize(NormalizationForm.FormC);

                    if (s_textHookerTextBacklog.Count is 10)
                    {
                        s_textHookerTextBacklog.RemoveLast();
                    }

                    textHookerTextNode = s_textHookerTextBacklog.AddFirst(normalizedTextHookerText);
                    s_textHookerTextChanged = true;
                }
                else
                {
                    textHookerTextNode = null;
                }

                ocrResult = OcrResult;
            }

            if (textHookerTextNode is null || ocrResult is null)
            {
                return;
            }

            if (!s_ocrTextChanged || !s_textHookerTextChanged)
            {
                return;
            }

            int maxParagraphTextLength = 0;
            int minParagraphTextLength = int.MaxValue;

            foreach (Paragraph paragraph in ocrResult.Paragraphs)
            {
                int paragraphTextLength = paragraph.Text.Length;
                if (paragraphTextLength > maxParagraphTextLength)
                {
                    maxParagraphTextLength = paragraphTextLength;
                }
                if (paragraphTextLength < minParagraphTextLength)
                {
                    minParagraphTextLength = paragraphTextLength;
                }
            }

            string textHookerText = "";
            while (textHookerTextNode is not null)
            {
                textHookerText = textHookerTextNode.Value + textHookerText;
                int textHookerTextLength = textHookerText.Length;
                if (textHookerTextLength / 2f > maxParagraphTextLength)
                {
                    break;
                }

                if (minParagraphTextLength / 2f > textHookerTextLength)
                {
                    textHookerTextNode = textHookerTextNode.Next;
                    continue;
                }

                Paragraph[] paragraphs = ocrResult.Paragraphs;
                for (int paragraphIndex = 0; paragraphIndex < paragraphs.Length; paragraphIndex++)
                {
                    Paragraph paragraph = paragraphs[paragraphIndex];
                    string paragraphText = paragraph.Text;
                    int paragraphTextLength = paragraphText.Length;
                    if (textHookerTextLength / 3f > paragraphTextLength
                        || paragraphTextLength / 3f > textHookerTextLength)
                    {
                        continue;
                    }

                    if (paragraphText == textHookerText)
                    {
                        while (textHookerTextNode.Previous is not null)
                        {
                            s_textHookerTextBacklog.Remove(textHookerTextNode.Previous);
                        }

                        s_textHookerTextChanged = false;
                        s_ocrTextChanged = false;

                        Console.WriteLine("OCR text is the same as TextHooker text.");
                        return;
                    }

                    if (TextCorrectionUtils.TryReplaceOcrTextWithTextHookerText(textHookerText, paragraphText, out string? resultText))
                    {
                        Console.WriteLine("Replaced OCR text with TextHooker text.");
                        Console.WriteLine($"OCR text:\n{paragraphText}");
                        Console.WriteLine($"Text hooker text:\n{resultText}\n");

                        Paragraph correctedParagraph = CloneParagraph(paragraph);
                        correctedParagraph.Text = resultText;
                        RebuildOcrResult(correctedParagraph);

                        Paragraph[] correctedParagraphs = (Paragraph[])ocrResult.Paragraphs.Clone();
                        correctedParagraphs[paragraphIndex] = correctedParagraph;
                        OcrResult correctedOcrResult = new(ocrResult.ImageProperties, ocrResult.WindowHandle, correctedParagraphs);

                        OcrResult = correctedOcrResult;

                        while (textHookerTextNode.Previous is not null)
                        {
                            s_textHookerTextBacklog.Remove(textHookerTextNode.Previous);
                        }

                        s_textHookerTextChanged = false;
                        s_ocrTextChanged = false;

                        return;
                    }
                }

                textHookerTextNode = textHookerTextNode.Next;
            }

            if (s_textHookerTextBacklog.First is not null && !s_mouseWasOverWordBoundingBox.Read())
            {
                Console.WriteLine($"Failed to replace OCR text with TextHooker text.\nCurrent text hooker text:\n{s_textHookerTextBacklog.First.Value}\n");
            }
        }
    }

    private static void OcredWindowProcess_Exited(object? sender, EventArgs e)
    {
        lock (s_inputLock)
        {
            if (ReferenceEquals(sender, s_ocredProcess))
            {
                HandleOcredWindowProcessExit();
            }
        }
    }

    public static void ClearOcrResult()
    {
        lock (s_inputLock)
        {
            HandleOcredWindowProcessExit();
        }
    }

    private static void HandleOcredWindowProcessExit()
    {
        OcrResult = null;
        s_ocredWindowHandle = 0;
        Process? ocredProcess = s_ocredProcess;
        if (ocredProcess is not null)
        {
            s_ocredProcess = null;
            ocredProcess.Exited -= OcredWindowProcess_Exited;
            ocredProcess.Dispose();
        }

        SendEmptyString();
    }

    private static void RebuildOcrResult(Paragraph paragraph)
    {
        int currentIndex = 0;

        string newParagraphText = paragraph.Text;
        foreach (Line line in paragraph.Lines)
        {
            int lineStartIndex = currentIndex;
            foreach (Word word in line.Words)
            {
                int wordStartIndex = currentIndex;
                if (word.Graphemes is not null)
                {
                    foreach (Grapheme grapheme in word.Graphemes)
                    {
                        int graphemeStartIndex = currentIndex;
                        for (int i = 0; i < grapheme.GraphemeCount; i++)
                        {
                            currentIndex += StringInfo.GetNextTextElementLength(newParagraphText.AsSpan(currentIndex));
                        }

                        ReadOnlySpan<char> newGraphemeSpan = newParagraphText.AsSpan(graphemeStartIndex, currentIndex - graphemeStartIndex);
                        if (!newGraphemeSpan.SequenceEqual(grapheme.Text))
                        {
                            grapheme.Text = new string(newGraphemeSpan);
                        }

                        int separatorStartIndex = currentIndex;
                        for (int i = 0; i < grapheme.SeparatorGraphemeCount; i++)
                        {
                            currentIndex += StringInfo.GetNextTextElementLength(newParagraphText.AsSpan(currentIndex));
                        }
                        grapheme.SeparatorCharLength = currentIndex - separatorStartIndex;
                    }
                }
                else
                {
                    for (int i = 0; i < word.GraphemeCount; i++)
                    {
                        currentIndex += StringInfo.GetNextTextElementLength(newParagraphText.AsSpan(currentIndex));
                    }
                }

                ReadOnlySpan<char> newWordSpan = newParagraphText.AsSpan(wordStartIndex, currentIndex - wordStartIndex);
                if (!newWordSpan.SequenceEqual(word.Text))
                {
                    word.Text = new string(newWordSpan);
                }

                int wordSeparatorStartIndex = currentIndex;
                for (int i = 0; i < word.SeparatorGraphemeCount; i++)
                {
                    currentIndex += StringInfo.GetNextTextElementLength(newParagraphText.AsSpan(currentIndex));
                }
                word.SeparatorCharLength = currentIndex - wordSeparatorStartIndex;
            }

            ReadOnlySpan<char> newLineSpan = newParagraphText.AsSpan(lineStartIndex, currentIndex - lineStartIndex);
            if (!newLineSpan.SequenceEqual(line.Text))
            {
                line.Text = new string(newLineSpan);
            }
        }

        Debug.Assert(currentIndex == newParagraphText.Length);
    }

    private static Paragraph CloneParagraph(Paragraph sourceParagraph)
    {
        Line[] lines = new Line[sourceParagraph.Lines.Length];
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            Line sourceLine = sourceParagraph.Lines[lineIndex];
            Word[] words = new Word[sourceLine.Words.Length];
            for (int wordIndex = 0; wordIndex < words.Length; wordIndex++)
            {
                Word sourceWord = sourceLine.Words[wordIndex];
                Grapheme[]? graphemes = null;
                if (sourceWord.Graphemes is not null)
                {
                    graphemes = new Grapheme[sourceWord.Graphemes.Length];
                    for (int graphemeIndex = 0; graphemeIndex < graphemes.Length; graphemeIndex++)
                    {
                        Grapheme sourceGrapheme = sourceWord.Graphemes[graphemeIndex];
                        graphemes[graphemeIndex] = new Grapheme(sourceGrapheme.Text, sourceGrapheme.BoundingBox, sourceGrapheme.GraphemeCount, sourceGrapheme.SeparatorGraphemeCount, sourceGrapheme.SeparatorCharLength);
                    }
                }

                words[wordIndex] = new Word(sourceWord.Text, sourceWord.BoundingBox, graphemes, sourceWord.GraphemeCount, sourceWord.SeparatorGraphemeCount, sourceWord.SeparatorCharLength);
            }

            lines[lineIndex] = new Line(sourceLine.BoundingBox, words, sourceLine.Text, sourceLine.WritingDirection);
        }

        return new Paragraph(sourceParagraph.BoundingBox, lines)
        {
            Text = sourceParagraph.Text
        };
    }

    private static OcrResult? GetOcrResultFromJson(string text)
    {
        try
        {
            OwocrOcrResult? owocrOcrResult = JsonSerializer.Deserialize(text, OcrResultJsonContext.Default.OwocrOcrResult);

            OcrResult? ocrResult = owocrOcrResult?.ToOcrResult();
            if (ocrResult is null)
            {
                return null;
            }

            int ocredWindowHandle = ocrResult.WindowHandle;
            if (ocredWindowHandle is not 0)
            {
                if (ocredWindowHandle == s_ocredWindowHandle)
                {
                    return ocrResult;
                }

                if (s_ocredProcess is not null)
                {
                    HandleOcredWindowProcessExit();
                }

                s_ocredWindowHandle = ocredWindowHandle;
                Process? ocredWindowProcess = WinApi.GetProcessByWindowHandle(s_ocredWindowHandle);
                s_ocredProcess = ocredWindowProcess;
                if (ocredWindowProcess is not null)
                {
                    try
                    {
                        ocredWindowProcess.Exited += OcredWindowProcess_Exited;
                        ocredWindowProcess.EnableRaisingEvents = true;
                        if (ocredWindowProcess.HasExited)
                        {
                            HandleOcredWindowProcessExit();
                            return null;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Cannot monitor the OCR window process: {ex.Message}");
                        s_ocredProcess = null;
                        ocredWindowProcess.Exited -= OcredWindowProcess_Exited;
                        ocredWindowProcess.Dispose();
                    }
                }
            }
            else if (s_ocredWindowHandle is not 0)
            {
                HandleOcredWindowProcessExit();
            }

            return ocrResult;
        }
        catch (JsonException ex)
        {
            Debug.WriteLine("GetOcrResult failed");
            Debug.WriteLine(ex.Message);
            return null;
        }
    }

    public static void HandleMouseMove(Point rawMousePosition)
    {
        if (ConfigManager.OutputIpcMethod is OutputIpcMethod.WebSocket && WebsocketServerUtils.Clients.IsEmpty)
        {
            return;
        }

        OcrResult? ocrResult = OcrResult;
        if (ocrResult is null)
        {
            return;
        }

        Rectangle imageProperties = ocrResult.ImageProperties;
        MagpieInfo? magpieInfo = MagpieUtils.GetMagpieInfo();
        Point mousePosition = MagpieUtils.GetMousePosition(rawMousePosition, magpieInfo);
        if (imageProperties.Contains(mousePosition))
        {
            if (ocrResult.WindowHandle is not 0)
            {
                if (!MagpieUtils.IsMouseDirectlyOver(rawMousePosition, mousePosition, ocrResult.WindowHandle, magpieInfo))
                {
                    SendEmptyString();

                    return;
                }
            }

            foreach (Paragraph paragraph in ocrResult.Paragraphs)
            {
                if (!paragraph.BoundingBox.IsMouseOver(mousePosition))
                {
                    continue;
                }

                Line[] lines = paragraph.Lines;
                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    Line line = lines[lineIndex];
                    if (!line.BoundingBox.IsMouseOver(mousePosition))
                    {
                        continue;
                    }

                    Word[] words = line.Words;
                    for (int wordIndex = 0; wordIndex < words.Length; wordIndex++)
                    {
                        Word word = words[wordIndex];
                        if (!word.BoundingBox.IsMouseOver(mousePosition))
                        {
                            continue;
                        }

                        string output;
                        if (ConfigManager.OutputType is OutputPayload.GraphemeInfo or OutputPayload.TextStartingFromPosition)
                        {
                            int charStartIndex = 0;
                            for (int prevLineIndex = 0; prevLineIndex < lineIndex; prevLineIndex++)
                            {
                                Line prevLine = lines[prevLineIndex];
                                charStartIndex += prevLine.Text.Length;
                            }

                            for (int prevWordIndex = 0; prevWordIndex < wordIndex; prevWordIndex++)
                            {
                                Word prevWord = words[prevWordIndex];
                                charStartIndex += prevWord.Text.Length + prevWord.SeparatorCharLength;
                            }

                            if (word.GraphemeCount > 1)
                            {
                                bool graphemeFound = false;
                                if (word.Graphemes is not null)
                                {
                                    for (int graphemeIndex = 0; graphemeIndex < word.Graphemes.Length; graphemeIndex++)
                                    {
                                        Grapheme grapheme = word.Graphemes[graphemeIndex];
                                        if (grapheme.BoundingBox.IsMouseOver(mousePosition))
                                        {
                                            int charOffsetWithinWord = 0;
                                            for (int i = 0; i < graphemeIndex; i++)
                                            {
                                                charOffsetWithinWord += word.Graphemes[i].Text.Length + word.Graphemes[i].SeparatorCharLength;
                                            }

                                            charStartIndex += charOffsetWithinWord;
                                            graphemeFound = true;
                                            break;
                                        }
                                    }
                                }

                                if (!graphemeFound)
                                {
                                    int graphemeCount = word.GraphemeCount;
                                    if (graphemeCount > 1)
                                    {
                                        int graphemeIndex = word.GetGraphemeIndexFromPosition(mousePosition, graphemeCount, line.WritingDirection);

                                        charStartIndex += word.Text.AsSpan().GetGraphemeCharIndex(graphemeIndex);
                                    }
                                }
                            }

                            if (ConfigManager.OutputType is OutputPayload.GraphemeInfo)
                            {
                                GraphemeInfo graphemeInfo = new(charStartIndex, paragraph.Text, line.WritingDirection is WritingDirection.TopToBottomRightToLeft);
                                output = JsonSerializer.Serialize(graphemeInfo, OcrResultJsonContext.Default.GraphemeInfo);
                            }
                            else // if (ConfigManager.OutputType is OutputType.TextStartingFromPosition)
                            {
                                output = paragraph.Text[charStartIndex..];
                            }
                        }
                        else if (ConfigManager.OutputType is OutputPayload.Paragraph)
                        {
                            output = paragraph.Text;
                        }
                        else if (ConfigManager.OutputType is OutputPayload.Line)
                        {
                            output = line.Text;
                        }
                        else if (ConfigManager.OutputType is OutputPayload.Word)
                        {
                            output = word.Text;
                        }
                        else // if (ConfigManager.OutputType is OutputPayload.Grapheme)
                        {
                            output = word.Text;

                            if (word.GraphemeCount > 1)
                            {
                                bool graphemeFound = false;
                                if (word.Graphemes is not null)
                                {
                                    foreach (Grapheme grapheme in word.Graphemes)
                                    {
                                        if (grapheme.BoundingBox.IsMouseOver(mousePosition))
                                        {
                                            output = grapheme.Text;
                                            graphemeFound = true;
                                            break;
                                        }
                                    }
                                }

                                if (!graphemeFound)
                                {
                                    int graphemeCount = word.GraphemeCount;
                                    if (graphemeCount > 1)
                                    {
                                        int graphemeIndex = word.GetGraphemeIndexFromPosition(mousePosition, graphemeCount, line.WritingDirection);
                                        int charIndex = word.Text.AsSpan().GetGraphemeCharIndex(graphemeIndex);
                                        output = StringInfo.GetNextTextElement(word.Text, charIndex);
                                    }
                                }
                            }
                        }

                        lock (s_outputDelayLock)
                        {
                            if (!ReferenceEquals(OcrResult, ocrResult))
                            {
                                return;
                            }

                            if (ConfigManager.OutputDelayInMilliseconds is 0)
                            {
                                if (SendOutput(output))
                                {
                                    s_mouseWasOverWordBoundingBox.SetTrue();
                                }
                            }
                            else
                            {
                                bool outputChanged = s_lastOutputText != output;
                                bool resultChanged = !ReferenceEquals(s_pendingOcrResult, ocrResult);
                                if (outputChanged)
                                {
                                    s_lastOutputText = output;
                                    s_outputDelayStartedTimestamp = Stopwatch.GetTimestamp();
                                }

                                s_pendingOcrResult = ocrResult;
                                if (outputChanged || resultChanged)
                                {
                                    double remainingMilliseconds = ConfigManager.OutputDelayInMilliseconds - Stopwatch.GetElapsedTime(s_outputDelayStartedTimestamp).TotalMilliseconds;
                                    _ = s_outputDelayTimer.Change(TimeSpan.FromMilliseconds(Math.Max(1, remainingMilliseconds)), Timeout.InfiniteTimeSpan);
                                }
                            }
                        }

                        return;
                    }
                }
            }
        }

        lock (s_outputDelayLock)
        {
            if (ReferenceEquals(OcrResult, ocrResult))
            {
                SendEmptyString();
            }
        }
    }

    private static bool SendOutput(string output)
    {
        if (ConfigManager.OutputIpcMethod is OutputIpcMethod.WebSocket)
        {
            WebsocketServerUtils.Broadcast(output);
            return true;
        }
        else // if (ConfigManager.OutputIpcMethod is OutputIpcMethod.Clipboard)
        {
            return WinApi.SetClipboardText(output);
        }
    }

    private static void OutputDelayTimerElapsed(object? state)
    {
        lock (s_outputDelayLock)
        {
            string? output = s_lastOutputText;
            if (output is not null)
            {
                if (!ReferenceEquals(s_pendingOcrResult, OcrResult))
                {
                    // Re-evaluate the latest queued cursor position against the newest OCR frame.
                    MouseMoveWorker.Signal();
                    return;
                }

                double remainingMilliseconds = ConfigManager.OutputDelayInMilliseconds - Stopwatch.GetElapsedTime(s_outputDelayStartedTimestamp).TotalMilliseconds;
                if (remainingMilliseconds > 0)
                {
                    _ = s_outputDelayTimer.Change(TimeSpan.FromMilliseconds(Math.Max(1, remainingMilliseconds)), Timeout.InfiniteTimeSpan);
                    return;
                }

                s_lastOutputText = null;
                s_pendingOcrResult = null;
                if (SendOutput(output))
                {
                    s_mouseWasOverWordBoundingBox.SetTrue();
                }
            }
        }
    }

    public static void SendEmptyString()
    {
        lock (s_outputDelayLock)
        {
            bool shouldSendEmpty = s_mouseWasOverWordBoundingBox.TrySetFalse();
            CancelPendingOutput();

            if (shouldSendEmpty && !SendOutput(""))
            {
                s_mouseWasOverWordBoundingBox.SetTrue();
            }
        }
    }

    private static void CancelPendingOutput()
    {
        if (s_lastOutputText is not null)
        {
            s_lastOutputText = null;
            s_pendingOcrResult = null;
            _ = s_outputDelayTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }
    }
}
