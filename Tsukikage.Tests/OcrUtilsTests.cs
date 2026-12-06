using System.Reflection;
using System.Text;
using System.Text.Json;
using Tsukikage.OCR;
using Tsukikage.OCR.OwOCR;
using Tsukikage.OCR.Tsukikage;

namespace Tsukikage.Tests;

[NonParallelizable]
file sealed class OcrUtilsTests
{
    [SetUp]
    public void SetUp()
    {
        OcrUtils.ClearOcrResult();
        SetConfig(nameof(ConfigManager.SendOcrLinesOnReceive), false);
    }

    [TearDown]
    public void TearDown()
    {
        OcrUtils.ClearOcrResult();
        SetConfig(nameof(ConfigManager.SendOcrLinesOnReceive), true);
    }

    [Test]
    public void JsonWithLeadingWhitespaceIsAccepted()
    {
        OcrUtils.ProcessWebSocketText(Encoding.UTF8.GetBytes("\r\n " + CreateOcrJson("愛の証")), false);

        Assert.That(OcrUtils.OcrResult, Is.Not.Null);
    }

    [Test]
    public void ShortLatestHookerMessageCanBeCombinedWithOlderMessages()
    {
        const string expected = "私はあなたを愛していますよ";
        OcrUtils.ProcessWebSocketText(Encoding.UTF8.GetBytes(expected[..^1]), true);
        OcrUtils.ProcessWebSocketText("よ"u8, true);
        OcrUtils.ProcessWebSocketText(Encoding.UTF8.GetBytes(CreateOcrJson(expected.Replace('す', '振'))), false);

        Assert.That(OcrUtils.OcrResult?.Paragraphs[0].Text, Is.EqualTo(expected));
    }

    [Test]
    public void MalformedUtf8KeepsThePreviousReplacementBehavior()
    {
        byte[] json = Encoding.UTF8.GetBytes(CreateOcrJson("x"));
        int textIndex = json.AsSpan().IndexOf("\"text\":\"x\""u8) + "\"text\":\"".Length;
        json[textIndex] = 0xFF;

        OcrUtils.ProcessWebSocketText(json, false);

        Assert.That(OcrUtils.OcrResult?.Paragraphs[0].Text, Is.EqualTo("\uFFFD"));
    }

    [Test]
    public void EmptyUtf8MessageClearsOcr()
    {
        OcrUtils.ProcessWebSocketText(Encoding.UTF8.GetBytes(CreateOcrJson("愛の証")), false);
        Assert.That(OcrUtils.OcrResult, Is.Not.Null);

        OcrUtils.ProcessWebSocketText([], false);

        Assert.That(OcrUtils.OcrResult, Is.Null);
    }

    [Test]
    public void WordOffsetsIncludePreviousLinesAndUnicodeSeparators()
    {
        string json = CreateOcrJson([["😀", "か\u3099"], ["証", "。"]], " ");
        OcrUtils.ProcessWebSocketText(Encoding.UTF8.GetBytes(json), false);
        Paragraph paragraph = OcrUtils.OcrResult!.Paragraphs[0];
        Word[] words = paragraph.Lines.SelectMany(static line => line.Words).ToArray();
        int[] expectedOffsets = [0, 3, 6, 8];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(words.Select(static word => word.ParagraphCharOffset), Is.EqualTo(expectedOffsets));
            foreach (Word word in words)
            {
                Assert.That(paragraph.Text.AsSpan(word.ParagraphCharOffset, word.Text.Length).ToString(), Is.EqualTo(word.Text));
            }
        }
    }

    [Test]
    public void WordOffsetsUseSymbolTextAndRestartForEachParagraph()
    {
        OwocrBoundingBox box = new(0.5f, 0.5f, 1, 1, null);
        OwocrImageProperties image = new(100, 100, 0, 0, 0);
        OwocrWord symbolWord = new("ignored", box, "　", [new("😀", box, " "), new("か\u3099", box, null)]);
        OwocrLine firstLine = new(box, [symbolWord, new("証", box, null)]);
        OwocrLine secondLine = new(box, [new("次", box, null)]);
        OwocrParagraph firstParagraph = new(box, [firstLine, secondLine], null);
        OwocrParagraph secondParagraph = new(box, [new(box, [new("別", box, null)])], null);
        OwocrOcrResult source = new(image, [firstParagraph, secondParagraph]);

        OcrResult result = source.ToOcrResult();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Paragraphs[0].Text, Is.EqualTo("😀 か\u3099　証次"));
            Assert.That(result.Paragraphs[0].Lines[0].Words[1].ParagraphCharOffset, Is.EqualTo(6));
            Assert.That(result.Paragraphs[0].Lines[1].Words[0].ParagraphCharOffset, Is.EqualTo(7));
            Assert.That(result.Paragraphs[1].Lines[0].Words[0].ParagraphCharOffset, Is.Zero);
        }
    }

    [Test]
    public void CorrectionUpdatesOffsetsWithoutMutatingThePreviousFrame()
    {
        const string expected = "青い空と白い𠮷が見えます";
        OcrUtils.ProcessWebSocketText(Encoding.UTF8.GetBytes(CreateOcrJson([["青い空と白い雲", "が見えます"]])), false);
        OcrResult previous = OcrUtils.OcrResult!;

        OcrUtils.ProcessWebSocketText(Encoding.UTF8.GetBytes(expected), true);
        Paragraph corrected = OcrUtils.OcrResult!.Paragraphs[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(corrected.Text, Is.EqualTo(expected));
            Assert.That(corrected.Lines[0].Words[1].ParagraphCharOffset, Is.EqualTo(8));
            Assert.That(corrected.Text[corrected.Lines[0].Words[1].ParagraphCharOffset..], Is.EqualTo("が見えます"));
            Assert.That(previous.Paragraphs[0].Lines[0].Words[1].ParagraphCharOffset, Is.EqualTo(7));
            Assert.That(previous.Paragraphs[0].Lines[0].Words[0].Text, Is.EqualTo("青い空と白い雲"));
        }
    }

    private static void SetConfig<T>(string name, T value)
    {
        PropertyInfo property = typeof(ConfigManager).GetProperty(name) ?? throw new InvalidOperationException(name);
        property.SetValue(null, value);
    }

    private static string CreateOcrJson(string text)
    {
        return CreateOcrJson([[text]]);
    }

    private static string CreateOcrJson(string[][] lines, string? separator = null)
    {
        var boundingBox = new { center_x = 0.5, center_y = 0.5, width = 1, height = 1, rotation_z = (float?)null };
        return JsonSerializer.Serialize(new
        {
            image_properties = new { width = 100, height = 100, x = (int?)null, y = (int?)null, window_handle = (int?)null },
            paragraphs = new[]
            {
                new
                {
                    bounding_box = boundingBox,
                    writing_direction = "LEFT_TO_RIGHT",
                    lines = lines.Select(words => new
                    {
                        bounding_box = boundingBox,
                        words = words.Select(text => new { text, separator, bounding_box = boundingBox }).ToArray()
                    }).ToArray()
                }
            }
        });
    }
}
