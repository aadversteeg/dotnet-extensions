using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Rdl;
using Ave.Extensions.Documents.Rdl.Model;
using static UnitTests.Extensions.Documents.Rdl.Rdl;

namespace UnitTests.Extensions.Documents.Rdl;

/// <summary>Sizes and their units, colours, and every word of every element that has words.</summary>
public class ValueTests
{
    private static RdlTextbox Box(string text) => (RdlTextbox)Read(text).Body.ReportItems[0];

    private static RdlStyle StyleOf(string style) => Box(Report(Styled(style))).Frame.Style!;

    [Theory]
    [InlineData("72pt", 72)]
    [InlineData("1in", 72)]
    [InlineData("2.54cm", 72)]
    [InlineData("25.4mm", 72)]
    [InlineData("0.5in", 36)]
    [InlineData(".5in", 36)]
    [InlineData("10PT", 10)]
    [InlineData(" 3pt ", 3)]
    [InlineData("0cm", 0)]
    public void A_size_keeps_its_text_and_has_its_points(string written, double points)
    {
        var text = Report($"<Rectangle Name=\"R\"><Top>{written}</Top></Rectangle>");
        var top = Read(text).Body.ReportItems[0].Frame.Top!;
        top.Length.Points.Should().BeApproximately(points, 1e-9);
        top.Text.Should().Be(written.Trim());
        top.Position.Should().Be(At(text, written.Trim()));
    }

    [Theory]
    [InlineData("12", "Invalid.Value")]
    [InlineData("pt", "Invalid.Value")]
    [InlineData("1,5cm", "Invalid.Value")]
    [InlineData("12px", "Invalid.Value")]
    [InlineData("1 2pt", "Invalid.Value")]
    [InlineData("1pc", "Unsupported.Value")]
    [InlineData("=1", "Invalid.Value")]
    [InlineData("-2pt", "Invalid.Value")]
    [InlineData("-0.1cm", "Invalid.Value")]
    public void A_size_that_cannot_be_read(string written, string code)
    {
        var text = Report($"<Rectangle Name=\"R\"><Width>{written}</Width></Rectangle>");
        var problem = Problem(text);
        problem.ShouldBe(code == "Invalid.Value" ? RdlErrorCodes.Invalid.Value : RdlErrorCodes.Unsupported.Value, At(text, written + "</Width>"));
        problem.Metadata![ErrorMetadataKeys.Property].Should().Be("Width");
    }

    [Fact]
    public void A_size_without_unit_says_so() =>
        Problem(Report("<Rectangle Name=\"R\"><Width>12</Width></Rectangle>")).Message.Should().Contain("has no unit");

    [Fact]
    public void A_background_colour_may_be_an_expression() =>
        StyleOf("<BackgroundColor>=\"Red\"</BackgroundColor>").BackgroundColor!.IsExpression.Should().BeTrue();

    [Theory]
    [InlineData("Red", 0xff, 0, 0)]
    [InlineData("red", 0xff, 0, 0)]
    [InlineData("LightGray", 0xd3, 0xd3, 0xd3)]
    [InlineData("LightGrey", 0xd3, 0xd3, 0xd3)]
    [InlineData("Gray", 0x80, 0x80, 0x80)]
    [InlineData("YellowGreen", 0x9a, 0xcd, 0x32)]
    [InlineData("AliceBlue", 0xf0, 0xf8, 0xff)]
    [InlineData("#E0E0E0", 0xe0, 0xe0, 0xe0)]
    [InlineData("#0a0B0c", 0x0a, 0x0b, 0x0c)]
    public void A_colour(string written, int red, int green, int blue)
    {
        var color = StyleOf($"<Color>{written}</Color>").Color!.Value;
        color.Value.Should().Be(new Color((byte)red, (byte)green, (byte)blue));
        color.Text.Should().Be(written);
    }

    [Theory]
    [InlineData("Transparent", "Unsupported.Value")]
    [InlineData("ButtonFace", "Unsupported.Value")]
    [InlineData("MenuHighlight", "Unsupported.Value")]
    [InlineData("#80FF0000", "Unsupported.Value")]
    [InlineData("RebeccaPurple", "Invalid.Value")]
    [InlineData("DarkGrey", "Invalid.Value")]
    [InlineData("#FFF", "Invalid.Value")]
    [InlineData("#GGGGGG", "Invalid.Value")]
    [InlineData("rgb(1,2,3)", "Invalid.Value")]
    public void A_colour_outside_the_subset_or_no_colour(string written, string code)
    {
        var text = Report(Styled($"<BackgroundColor>{written}</BackgroundColor>"));
        Problem(text).ShouldBe(code == "Invalid.Value" ? RdlErrorCodes.Invalid.Value : RdlErrorCodes.Unsupported.Value, At(text, written + "</"), written);
    }

    [Fact]
    public void The_named_colours_are_the_specifications_list() =>
        Ave.Extensions.Documents.Rdl.Reading.RdlColors.Named.Count.Should().Be(141); // 140 names with a fixed value, and LightGrey

    [Fact]
    public void A_colour_may_be_an_expression() =>
        StyleOf("<BackgroundColor>=\"Red\"</BackgroundColor>").BackgroundColor!.IsExpression.Should().BeTrue();

    [Theory]
    [InlineData("<Border><Style>None</Style></Border>", "Border", "None")]
    [InlineData("<Border><Style>Solid</Style></Border>", "Border", "Solid")]
    [InlineData("<Border><Style>Default</Style></Border>", "Border", "Default")]
    [InlineData("<TopBorder><Style>Solid</Style></TopBorder>", "TopBorder", "Solid")]
    [InlineData("<BottomBorder><Style>None</Style></BottomBorder>", "BottomBorder", "None")]
    [InlineData("<LeftBorder><Style>solid</Style></LeftBorder>", "LeftBorder", "Solid")]
    [InlineData("<RightBorder><Style>Default</Style></RightBorder>", "RightBorder", "Default")]
    public void Border_styles(string style, string side, string expected)
    {
        var read = StyleOf(style);
        var border = side switch
        {
            "Border" => read.Border,
            "TopBorder" => read.TopBorder,
            "BottomBorder" => read.BottomBorder,
            "LeftBorder" => read.LeftBorder,
            _ => read.RightBorder,
        };
        border!.Style!.Value.Should().Be(Enum.Parse<RdlBorderStyle>(expected));
    }

    [Fact]
    public void A_border_has_its_colour_and_width()
    {
        var border = StyleOf("<Border><Style>Solid</Style><Color>Black</Color><Width>0.5pt</Width></Border>").Border!;
        border.Color!.Value.Value.Should().Be(Color.Black);
        border.Width!.Value.Length.Points.Should().Be(0.5);
    }

    [Theory]
    [InlineData("Dotted")]
    [InlineData("Dashed")]
    [InlineData("Double")]
    [InlineData("DashDot")]
    [InlineData("DashDotDot")]
    [InlineData("Groove")]
    [InlineData("Ridge")]
    [InlineData("Inset")]
    [InlineData("WindowInset")]
    [InlineData("Outset")]
    public void Other_border_styles_are_refused(string word) =>
        Problem(Report(Styled($"<Border><Style>{word}</Style></Border>"))).Code.Should().Be(RdlErrorCodes.Unsupported.Value);

    [Theory]
    [InlineData("<FontStyle>Normal</FontStyle>", "FontStyle", "Normal")]
    [InlineData("<FontStyle>Italic</FontStyle>", "FontStyle", "Italic")]
    [InlineData("<FontWeight>Normal</FontWeight>", "FontWeight", "Normal")]
    [InlineData("<FontWeight>Bold</FontWeight>", "FontWeight", "Bold")]
    [InlineData("<TextAlign>Left</TextAlign>", "TextAlign", "Left")]
    [InlineData("<TextAlign>Right</TextAlign>", "TextAlign", "Right")]
    [InlineData("<TextAlign>Center</TextAlign>", "TextAlign", "Center")]
    [InlineData("<TextAlign>General</TextAlign>", "TextAlign", "General")]
    [InlineData("<TextDecoration>None</TextDecoration>", "TextDecoration", "None")]
    public void Style_words(string style, string property, string word)
    {
        var read = StyleOf(style);
        object? value = property switch
        {
            "FontStyle" => read.FontStyle!.Value,
            "FontWeight" => read.FontWeight!.Value,
            "TextAlign" => read.TextAlign!.Value,
            _ => read.TextDecoration!.Value,
        };
        value!.ToString().Should().Be(word);
    }

    [Theory]
    [InlineData("<FontStyle>Default</FontStyle>", "Unsupported.Value")]
    [InlineData("<FontWeight>SemiBold</FontWeight>", "Unsupported.Value")]
    [InlineData("<FontWeight>Thin</FontWeight>", "Unsupported.Value")]
    [InlineData("<TextAlign>Justify</TextAlign>", "Unsupported.Value")]
    [InlineData("<TextDecoration>LineThrough</TextDecoration>", "Unsupported.Value")]
    [InlineData("<TextDecoration>Overline</TextDecoration>", "Unsupported.Value")]
    [InlineData("<FontStyle>Oblique</FontStyle>", "Invalid.Value")]
    [InlineData("<FontWeight>700</FontWeight>", "Invalid.Value")]
    [InlineData("<TextAlign>Middle</TextAlign>", "Invalid.Value")]
    [InlineData("<Border><Style>Wavy</Style></Border>", "Invalid.Value")]
    [InlineData("<NumeralVariant>8</NumeralVariant>", "Invalid.Value")]
    public void Style_words_outside_the_subset_or_unknown(string style, string code) =>
        Problem(Report(Styled(style))).Code.Should().Be(code == "Invalid.Value" ? RdlErrorCodes.Invalid.Value : RdlErrorCodes.Unsupported.Value);

    [Fact]
    public void An_empty_style_element_is_absent()
    {
        var style = StyleOf("<TextAlign /><Color></Color><FontFamily />");
        style.TextAlign.Should().BeNull();
        style.Color.Should().BeNull();
        style.FontFamily.Should().BeNull();
    }

    [Fact]
    public void The_text_style_elements_are_read()
    {
        var style = StyleOf("<FontFamily>Lato</FontFamily><FontSize>9pt</FontSize><Format>n2</Format><Language>nl-NL</Language><NumeralLanguage>en-US</NumeralLanguage><NumeralVariant>2</NumeralVariant><PaddingLeft>1pt</PaddingLeft><PaddingRight>2pt</PaddingRight><PaddingTop>3pt</PaddingTop><PaddingBottom>4pt</PaddingBottom>");
        style.FontFamily!.Value.Should().Be("Lato");
        style.FontSize!.Value.Length.Points.Should().Be(9);
        style.Format!.Value.Should().Be("n2");
        style.Language!.Value.Should().Be("nl-NL");
        style.NumeralLanguage!.Value.Should().Be("en-US");
        style.NumeralVariant!.Value.Should().Be(2);
        new[] { style.PaddingLeft!, style.PaddingRight!, style.PaddingTop!, style.PaddingBottom! }.Select(padding => padding.Value.Length.Points).Should().Equal(1, 2, 3, 4);
    }

    [Theory]
    [InlineData("<Sizing>Fit</Sizing>", "Fit")]
    [InlineData("<Sizing>FitProportional</Sizing>", "FitProportional")]
    public void Image_sizings(string sizing, string expected)
    {
        var text = Report($"<Image Name=\"I\"><Source>Embedded</Source><Value>logo</Value>{sizing}</Image>", "<EmbeddedImages><EmbeddedImage Name=\"logo\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>");
        var report = Read(text);
        ((RdlImage)report.Body.ReportItems[0]).Sizing.Should().Be(Enum.Parse<RdlSizing>(expected));
        report.EmbeddedImages[0].Data.ToArray().Should().Equal(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A);
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("image/jpeg")]
    [InlineData("")]
    public void A_mime_type_on_an_embedded_image_item_is_ignored(string mime)
    {
        var text = Report($"<Image Name=\"I\"><Source>Embedded</Source><Value>logo</Value><MIMEType>{mime}</MIMEType><Sizing>Fit</Sizing></Image>", "<EmbeddedImages><EmbeddedImage Name=\"logo\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>");
        var image = (RdlImage)Read(text).Body.ReportItems[0];
        image.Value.Value.Should().Be("logo");
        image.Sizing.Should().Be(RdlSizing.Fit);
    }

    [Theory]
    [InlineData("<MIMEType Foo=\"1\">image/png</MIMEType>", "Unsupported.Element", "Foo")]
    [InlineData("<MIMEType><X /></MIMEType>", "Invalid.Schema", "X")]
    [InlineData("<MIMEType>=Fields!K.Value</MIMEType>", "Invalid.Value", "=Fields!K.Value")]
    public void A_mime_type_on_an_image_item_takes_no_attribute_child_or_expression(string mime, string code, string value)
    {
        var text = Report($"<Image Name=\"I\"><Source>Embedded</Source><Value>logo</Value>{mime}</Image>", "<EmbeddedImages><EmbeddedImage Name=\"logo\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>");
        var problem = Problem(text);
        problem.Code.ToString().Should().Be("Documents.Rdl." + code, problem.Message);
        ValueOf(problem).Should().Be(value);
    }

    [Theory]
    [InlineData("<Color>=\"Red\"</Color>", "Color")]
    [InlineData("<FontFamily>=\"Lato\"</FontFamily>", "FontFamily")]
    [InlineData("<FontSize>=\"10pt\"</FontSize>", "FontSize")]
    [InlineData("<FontStyle>=\"Italic\"</FontStyle>", "FontStyle")]
    [InlineData("<FontWeight>=\"Bold\"</FontWeight>", "FontWeight")]
    [InlineData("<TextDecoration>=\"None\"</TextDecoration>", "TextDecoration")]
    [InlineData("<TextAlign>=\"Right\"</TextAlign>", "TextAlign")]
    [InlineData("<PaddingLeft>=\"2pt\"</PaddingLeft>", "PaddingLeft")]
    [InlineData("<PaddingRight>=\"2pt\"</PaddingRight>", "PaddingRight")]
    [InlineData("<PaddingTop>=\"2pt\"</PaddingTop>", "PaddingTop")]
    [InlineData("<PaddingBottom>=\"2pt\"</PaddingBottom>", "PaddingBottom")]
    [InlineData("<Border><Style>=\"Solid\"</Style></Border>", "Style")]
    [InlineData("<TopBorder><Color>=\"Red\"</Color></TopBorder>", "Color")]
    [InlineData("<BottomBorder><Width>=\"1pt\"</Width></BottomBorder>", "Width")]
    public void A_style_expression_other_than_the_background_is_outside_the_subset(string style, string property)
    {
        var text = Report(Textbox("x", $"<Style>{style}</Style>"));
        var problem = Problem(text);
        problem.ShouldBe(RdlErrorCodes.Unsupported.Expression, At(text, "=\"", "<Style>"));
        problem.Metadata![ErrorMetadataKeys.Property].Should().Be(property);
        Read(Report(Textbox("x", "<Style><BackgroundColor>=\"Red\"</BackgroundColor></Style>"))).Body.ReportItems[0].Frame.Style!.BackgroundColor!.IsExpression.Should().BeTrue();
    }

    [Theory]
    [InlineData("<Source>Embedded</Source><Value>logo</Value><Sizing>Stretch</Sizing>", "Stretch", "Invalid.Value")]
    [InlineData("<Source>Inline</Source><Value>logo</Value>", "Inline", "Invalid.Value")]
    public void Image_words_that_RDL_does_not_have(string image, string value, string code)
    {
        var text = Report($"<Image Name=\"I\">{image}</Image>", "<EmbeddedImages><EmbeddedImage Name=\"logo\"><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>");
        Problem(text).ShouldBe(code == "Invalid.Value" ? RdlErrorCodes.Invalid.Value : RdlErrorCodes.Unsupported.Value, At(text, value), value);
    }

    [Theory]
    [InlineData("image/gif", "Unsupported.Value")]
    [InlineData("image/bmp", "Unsupported.Value")]
    [InlineData("image/x-png", "Unsupported.Value")]
    [InlineData("text/plain", "Invalid.Value")]
    public void Mime_types(string mime, string code) =>
        Problem(Report(string.Empty, $"<EmbeddedImages><EmbeddedImage Name=\"i\"><MIMEType>{mime}</MIMEType><ImageData>iVBORw0KGgo=</ImageData></EmbeddedImage></EmbeddedImages>")).Code
            .Should().Be(code == "Invalid.Value" ? RdlErrorCodes.Invalid.Value : RdlErrorCodes.Unsupported.Value);

    [Fact]
    public void Broken_base64_image_data_is_invalid()
    {
        var text = Report(string.Empty, "<EmbeddedImages><EmbeddedImage Name=\"i\"><MIMEType>image/png</MIMEType><ImageData>not*base64</ImageData></EmbeddedImage></EmbeddedImages>");
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Value, At(text, "not*base64"));
    }

    [Theory]
    [InlineData("String")]
    [InlineData("Integer")]
    public void Parameter_data_types(string word) =>
        Read(Report(string.Empty, $"<ReportParameters><ReportParameter Name=\"P\"><DataType>{word}</DataType><Nullable>true</Nullable><AllowBlank>false</AllowBlank><DefaultValue><Values><Value>a</Value><Value xsi:nil=\"true\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" /></Values></DefaultValue><Prompt>Pick</Prompt></ReportParameter></ReportParameters>"))
            .Parameters[0].Should().Match<RdlReportParameter>(parameter => parameter.DataType == Enum.Parse<RdlDataType>(word) && parameter.Nullable == true && parameter.AllowBlank == false && parameter.DefaultValues!.Value.Count == 2);

    [Theory]
    [InlineData("Boolean", "Unsupported.Value")]
    [InlineData("DateTime", "Unsupported.Value")]
    [InlineData("Float", "Unsupported.Value")]
    [InlineData("Text", "Invalid.Value")]
    public void Other_parameter_data_types(string word, string code) =>
        Problem(Report(string.Empty, $"<ReportParameters><ReportParameter Name=\"P\"><DataType>{word}</DataType></ReportParameter></ReportParameters>")).Code
            .Should().Be(code == "Invalid.Value" ? RdlErrorCodes.Invalid.Value : RdlErrorCodes.Unsupported.Value);

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("True", true)]
    public void Booleans(string word, bool expected) =>
        Box(Report(Textbox("x", $"<CanGrow>{word}</CanGrow>"))).CanGrow.Should().Be(expected);

    [Theory]
    [InlineData("<CanGrow>yes</CanGrow>")]
    [InlineData("<KeepTogether>1</KeepTogether>")]
    [InlineData("<ZIndex>-1</ZIndex>")]
    [InlineData("<ZIndex>one</ZIndex>")]
    public void Values_that_are_not_their_type(string element) =>
        Problem(Report(Textbox("x", element))).Code.Should().Be(RdlErrorCodes.Invalid.Value);

    [Theory]
    [InlineData("<Visibility><Hidden>true</Hidden></Visibility>", false)]
    [InlineData("<Visibility><Hidden>=Parameters!P.Value = \"x\"</Hidden></Visibility>", true)]
    public void Hidden_is_a_constant_or_an_expression(string visibility, bool expression)
    {
        var hidden = Box(Report(Textbox("x", visibility), "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType></ReportParameter></ReportParameters>")).Frame.Hidden!;
        hidden.IsExpression.Should().Be(expression);
        if (!expression)
        {
            hidden.Value.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData("1", false)]
    [InlineData("0", true)]
    [InlineData("x", true)]
    public void Columns_of_one_are_skipped(string columns, bool refused) =>
        Problems(Report(Textbox("x"), $"<Page><Columns>{columns}</Columns><ColumnSpacing>1cm</ColumnSpacing></Page>")).Any().Should().Be(refused);

    [Theory]
    [InlineData("1pt", true)]
    [InlineData("200pt", true)]
    [InlineData("10pt", true)]
    [InlineData("0.5pt", false)]
    [InlineData("0pt", false)]
    [InlineData("201pt", false)]
    [InlineData("3in", false)]
    public void A_font_size_lies_from_1_to_200_points(string size, bool read)
    {
        var text = Report(Styled($"<FontSize>{size}</FontSize>"));
        if (read)
        {
            Read(text);
        }
        else
        {
            Problem(text).ShouldBe(RdlErrorCodes.Invalid.Value, At(text, size + "<"), size);
        }
    }

    [Theory]
    [InlineData("<Language>en-US</Language>")]
    [InlineData("<Language>nl-NL</Language>")]
    [InlineData("<NumeralLanguage>nl-NL</NumeralLanguage>")]
    [InlineData("<NumeralVariant>1</NumeralVariant>")]
    [InlineData("<NumeralVariant>2</NumeralVariant>")]
    [InlineData("<Format>n2</Format>")]
    [InlineData("<Format>n3</Format>")]
    [InlineData("<Format>n4</Format>")]
    [InlineData("<Format>f2</Format>")]
    [InlineData("<Format>yyyy-MM-dd</Format>")]
    [InlineData("<Format>MMMM yyyy</Format>")]
    [InlineData("<Format>MM-dd-yyyy</Format>")]
    [InlineData("<Format>dd/MM/yyyy</Format>")]
    public void Languages_numerals_and_formats_of_the_subset(string style) =>
        Read(Report(Styled(style)));

    [Theory]
    [InlineData("<Language>de-CH</Language>", "de-CH")]
    [InlineData("<Language>en-us</Language>", "en-us")]
    [InlineData("<Language>=\"en-US\"</Language>", "=\"en-US\"")]
    [InlineData("<NumeralLanguage>ar-SA</NumeralLanguage>", "ar-SA")]
    [InlineData("<NumeralVariant>3</NumeralVariant>", "3")]
    [InlineData("<NumeralVariant>=1</NumeralVariant>", "=1")]
    [InlineData("<Format>N2</Format>", "N2")]
    [InlineData("<Format>C</Format>", "C")]
    [InlineData("<Format>=\"n2\"</Format>", "=\"n2\"")]
    public void Other_languages_numerals_and_formats_are_refused(string style, string value)
    {
        var text = Report(Styled(style));
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Value, At(text, value + "<"), value);
    }

    [Theory]
    [InlineData("<Language>fr-FR</Language>", "fr-FR")]
    [InlineData("<Language>=Parameters!P.Value</Language>", "=Parameters!P.Value")]
    public void The_report_language_is_en_US_or_nl_NL(string language, string value)
    {
        Read(Report(Textbox("x"), "<Language>nl-NL</Language>")).Language!.Value.Should().Be("nl-NL");
        var text = Report(Textbox("x"), language + "<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType></ReportParameter></ReportParameters>");
        Problem(text).ShouldBe(RdlErrorCodes.Unsupported.Value, At(text, value + "<"), value);
    }

    [Fact]
    public void Image_data_must_start_with_the_png_signature()
    {
        var text = Report(string.Empty, "<EmbeddedImages><EmbeddedImage Name=\"i\"><MIMEType>image/png</MIMEType><ImageData>SGVsbG8=</ImageData></EmbeddedImage></EmbeddedImages>");
        Problem(text).ShouldBe(RdlErrorCodes.Invalid.Value, At(text, "SGVsbG8="));
    }
}
