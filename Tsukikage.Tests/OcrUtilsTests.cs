using System.Reflection;
using System.Text.Json;
using Tsukikage.OCR;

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
        OcrUtils.ProcessWebSocketText("\r\n " + CreateOcrJson("愛の証"), false);

        Assert.That(OcrUtils.OcrResult, Is.Not.Null);
    }

    [Test]
    public void ShortLatestHookerMessageCanBeCombinedWithOlderMessages()
    {
        const string expected = "私はあなたを愛していますよ";
        OcrUtils.ProcessWebSocketText(expected[..^1], true);
        OcrUtils.ProcessWebSocketText("よ", true);
        OcrUtils.ProcessWebSocketText(CreateOcrJson(expected.Replace('す', '振')), false);

        Assert.That(OcrUtils.OcrResult?.Paragraphs[0].Text, Is.EqualTo(expected));
    }

    private static void SetConfig<T>(string name, T value)
    {
        PropertyInfo property = typeof(ConfigManager).GetProperty(name) ?? throw new InvalidOperationException(name);
        property.SetValue(null, value);
    }

    private static string CreateOcrJson(string text)
    {
        string encodedText = JsonSerializer.Serialize(text);
        return $$$"""
            {"image_properties":{"width":100,"height":100,"x":null,"y":null,"window_handle":null},"paragraphs":[
              {"bounding_box":{"center_x":0.5,"center_y":0.5,"width":1,"height":1,"rotation_z":null},
               "writing_direction":"LEFT_TO_RIGHT","lines":[
                {"bounding_box":{"center_x":0.5,"center_y":0.5,"width":1,"height":1,"rotation_z":null},"words":[
                  {"text":{{{encodedText}}},"separator":null,"bounding_box":{"center_x":0.5,"center_y":0.5,"width":1,"height":1,"rotation_z":null}}
                ]}
              ]}
            ]}
            """;
    }
}
