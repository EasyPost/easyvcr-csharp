using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using EasyVCR.InternalUtilities.JSON;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyVCR.Tests
{
    [TestClass]
    public class CensorsTest
    {
        /// <summary>
        ///     Test that credential headers are censored, and replay still works, when no censors are configured
        /// </summary>
        [TestMethod]
        [DataRow("no_settings")]
        [DataRow("default_settings")]
        [DataRow("null_censors")]
        public async Task TestDefaultCensors(string scenario)
        {
            AdvancedSettings? settings = scenario switch
            {
                "default_settings" => new AdvancedSettings(),
                "null_censors" => new AdvancedSettings { Censors = null },
                _ => null
            };

            var cassette = await RecordCredentials($"test_default_censors_{scenario}", settings);

            var interaction = cassette.Read().Single();
            Assert.AreEqual("*****", interaction.Request.RequestHeaders["Authorization"]);
            Assert.AreEqual("*****", interaction.Request.RequestHeaders["X-Api-Key"]);
            Assert.AreEqual("*****", interaction.Response.ResponseHeaders["Set-Cookie"]);
            Assert.AreEqual("application/json", interaction.Request.RequestHeaders["Accept"]);
            Assert.AreEqual("{\"id\":\"shp_123\"}", interaction.Response.Body);

            // the credentials used when replaying don't need to match the ones used when recording
            var client = HttpClients.NewHttpClient(cassette, Mode.Replay, settings);
            var response = await client.SendAsync(CredentialRequest("other"));
            Assert.AreEqual("{\"id\":\"shp_123\"}", await response.Content.ReadAsStringAsync());
        }

        /// <summary>
        ///     Test that censoring can be turned off
        /// </summary>
        [TestMethod]
        public async Task TestNoCensors()
        {
            var cassette = await RecordCredentials("test_no_censors", new AdvancedSettings { Censors = new Censors() });

            Assert.AreEqual("Bearer secret", cassette.Read().Single().Request.RequestHeaders["Authorization"]);
        }

        private static async Task<Cassette> RecordCredentials(string cassetteName, AdvancedSettings? settings)
        {
            var cassette = TestUtils.GetCassette(cassetteName);
            cassette.Erase(); // Erase cassette before recording
            var client = HttpClients.NewHttpClientWithHandler(new FakeServer(), cassette, Mode.Record, settings);
            await client.SendAsync(CredentialRequest("secret"));
            return cassette;
        }

        private static HttpRequestMessage CredentialRequest(string credential)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/shipments");
            request.Headers.Add("Authorization", $"Bearer {credential}");
            request.Headers.Add("X-Api-Key", credential);
            request.Headers.Add("Accept", "application/json");
            return request;
        }

        private class FakeServer : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"id\":\"shp_123\"}"),
                    RequestMessage = request
                };
                response.Headers.Add("Set-Cookie", "session=secret");
                return Task.FromResult(response);
            }
        }

        /// <summary>
        ///     Test that, when we don't know the content type, we throw an exception
        /// </summary>
        [TestMethod]
        public void TestApplyBodyParametersCensorsNoContentType()
        {
            const string body = "{\"foo\":\"bar\"}";
            InternalUtilities.ContentType? contentType = null;

            var censors = new Censors();

            Assert.ThrowsException<VCRException>(() => censors.ApplyBodyParametersCensors(body, contentType));
        }

        /// <summary>
        ///     Test that, when the body is empty, we return the original body unmodified (empty string)
        /// </summary>
        [TestMethod]
        public void TestApplyBodyParametersCensorsEmptyStringReturnsOriginalString()
        {
            const string body = "";
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Json;

            var censors = new Censors();

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual(body, result);
        }

        /// <summary>
        ///     Test that, when no body censors are configured, we return the original body unmodified
        /// </summary>
        [TestMethod]
        public void TestApplyBodyParametersCensorsNoCensorsReturnsOriginalString()
        {
            const string body = "{\"foo\":\"bar\"}";
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Json;

            var censors = new Censors();

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual(body, result);
        }

        /// <summary>
        ///     Test that, when the content type is text (not JSON), we return the original body unmodified (we don't censor raw text currently)
        /// </summary>
        [TestMethod]
        public void TestApplyBodyParametersCensorsTextContentTypeReturnsOriginalString()
        {
            const string body = "text here";
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Text;

            var censors = new Censors();

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual(body, result);
        }

        /// <summary>
        ///     Test that, when the content type is HTML (not JSON), we return the original body unmodified (we don't censor HTML currently)
        /// </summary>
        [TestMethod]
        public void TestApplyBodyParametersCensorsHtmlContentTypeReturnsOriginalString()
        {
            const string body = "html code here";
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Html;

            var censors = new Censors();

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual(body, result);
        }

        /// <summary>
        ///     Test that, when the content type is XML (not JSON), we return the original body unmodified (we don't censor XML currently)
        /// </summary>
        [TestMethod]
        public void TestApplyBodyParametersCensorsXmlContentTypeReturnsOriginalString()
        {
            const string body = "xml code here";
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Xml;

            var censors = new Censors();

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual(body, result);
        }

        /// <summary>
        ///     Test that, when no headers are provided, we return the original headers unmodified (empty dictionary)
        /// </summary>
        [TestMethod]
        public void TestApplyHeaderCensorsNoHeadersReturnsOriginalHeaders()
        {
            var headers = new Dictionary<string, string> { };

            var censors = new Censors();

            var result = censors.ApplyHeaderCensors(headers);

            Assert.AreEqual(headers, result);
        }

        /// <summary>
        ///     Test that, when no header censors are configured, we return the original headers unmodified
        /// </summary>
        [TestMethod]
        public void TestApplyHeaderCensorsNoCensorsReturnsOriginalHeaders()
        {
            var headers = new Dictionary<string, string> { { "foo", "bar" } };

            var censors = new Censors();

            var result = censors.ApplyHeaderCensors(headers);

            Assert.AreEqual(headers, result);
        }

        /// <summary>
        ///     Test that, when no URL is provided, we return the original URL unmodified (null)
        /// </summary>
        [TestMethod]
        public void TestApplyUrlCensorsNoUrlReturnsOriginalUrl()
        {
            string? url = null;

            var censors = new Censors();

            var result = censors.ApplyUrlCensors(url);

            Assert.AreEqual(url, result);
        }

        /// <summary>
        ///     Test that, when no URL censors are configured, we return the original URL unmodified
        /// </summary>
        [TestMethod]
        public void TestApplyUrlCensorsNoQueryOrPathCensorsReturnsOriginalUrl()
        {
            const string url = "some url";

            var censors = new Censors();

            var result = censors.ApplyUrlCensors(url);

            Assert.AreEqual(url, result);
        }

        /// <summary>
        ///     Test that, when no path is provided, we return the original path unmodified (null)
        /// </summary>
        [TestMethod]
        public void TestApplyPathElementsCensorsNoUrlReturnsOriginalUrl()
        {
            string? url = null;

            var censors = new Censors();

            var result = censors.ApplyPathElementsCensors(url);

            Assert.AreEqual(url, result);
        }

        /// <summary>
        ///     Test that, when no path censors are configured, we return the original path unmodified
        /// </summary>
        [TestMethod]
        public void TestApplyPathElementsCensorsNoCensorsReturnsOriginalUrl()
        {
            const string url = "some url";

            var censors = new Censors();

            var result = censors.ApplyPathElementsCensors(url);

            Assert.AreEqual(url, result);
        }

        /// <summary>
        ///     Test TextCensorElement works for XML bodies
        /// </summary>
        [TestMethod]
        public async Task TestTextCensorOnXml()
        {
            var cassette = TestUtils.GetCassette("test_text_censor_on_xml");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor the word "my-label"
                        new TextCensorElement("my-label", false),
                    }),
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetXmlDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var xmlData = await fakeDataService.GetXmlData();

            Assert.IsNotNull(xmlData);
            var xmlDocument = new XmlDocument();
            xmlDocument.LoadXml(xmlData);

            // word "my-label" should be censored
            // for testing purposes, we know this exists as the "label" property of the "heading" node
            var nodes = xmlDocument.SelectNodes("//heading");
            Assert.IsNotNull(nodes);
            foreach (XmlNode node in nodes)
            {
                Assert.AreEqual(censorString, node.Attributes["label"].Value);
            }
        }

        /// <summary>
        ///     Test KeyCensorElement works for XML bodies
        /// </summary>
        [TestMethod]
        public async Task TestKeyCensorOnXml()
        {
            var cassette = TestUtils.GetCassette("test_key_censor_on_xml");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor the value of the "heading" key
                        new KeyCensorElement("heading", false),
                    }),
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetXmlDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var xmlData = await fakeDataService.GetXmlData();

            Assert.IsNotNull(xmlData);
            var xmlDocument = new XmlDocument();
            xmlDocument.LoadXml(xmlData);

            // whole value of "heading" node should be censored
            var nodes = xmlDocument.SelectNodes("//heading");
            Assert.IsNotNull(nodes);
            foreach (XmlNode node in nodes)
            {
                Assert.AreEqual(censorString, node.InnerText);
            }
        }

        /// <summary>
        ///     Test RegexCensorElement works for XML bodies
        /// </summary>
        [TestMethod]
        public async Task TestRegexCensorOnXml()
        {
            var cassette = TestUtils.GetCassette("test_regex_censor_on_xml");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor any value that looks like a date stamp
                        new RegexCensorElement(@"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}", false),
                    }),
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetXmlDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var xmlData = await fakeDataService.GetXmlData();

            Assert.IsNotNull(xmlData);
            var xmlDocument = new XmlDocument();
            xmlDocument.LoadXml(xmlData);

            // all values that look like date stamps should be censored
            // for testing purposes, we know this is stored in the "date" node
            var nodes = xmlDocument.SelectNodes("//date");
            Assert.IsNotNull(nodes);
            foreach (XmlNode node in nodes)
            {
                Assert.AreEqual(censorString, node.InnerText);
            }
        }

        [TestMethod]
        public async Task TestTextCensorOnHtml()
        {
            var cassette = TestUtils.GetCassette("test_text_censor_on_html");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            const string textToCensor = "This is some text";
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor the text
                        new TextCensorElement(textToCensor, false),
                    }),
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetHtmlDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var textData = await fakeDataService.GetHtmlData();

            Assert.IsNotNull(textData);

            // censored word should no longer exist, and censor string should exist
            Assert.IsFalse(textData.Contains(textToCensor));
            Assert.IsTrue(textData.Contains(censorString));
        }

        [TestMethod]
        public async Task TestRegexCensorOnHtml()
        {
            var cassette = TestUtils.GetCassette("test_regex_censor_on_html");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            const string pattern = "</body>"; // censor the closing body tag
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor the pattern
                        new RegexCensorElement(pattern, false),
                    }),
                MatchRules = new MatchRules().ByMethod().ByBaseUrl()
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetHtmlDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var textData = await fakeDataService.GetHtmlData();

            Assert.IsNotNull(textData);

            // censored pattern should no longer exist, and censor string should exist
            Assert.IsFalse(Regex.IsMatch(textData, pattern));
            Assert.IsTrue(textData.Contains(censorString));
        }

        /// <summary>
        ///     Test TextCensorElement works for plain text bodies
        /// </summary>
        [TestMethod]
        public async Task TestTextCensorOnText()
        {
            var cassette = TestUtils.GetCassette("test_text_censor_on_text");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            const string textToCensor = "free of charge, to any person obtaining";
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor the text
                        new TextCensorElement(textToCensor, false),
                    }),
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetRawDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var textData = await fakeDataService.GetRawData();

            Assert.IsNotNull(textData);

            // censored word should no longer exist, and censor string should exist
            Assert.IsFalse(textData.Contains(textToCensor));
            Assert.IsTrue(textData.Contains(censorString));
        }

        /// <summary>
        ///     Test RegexCensorElement works for plain text bodies
        /// </summary>
        [TestMethod]
        public async Task TestRegexCensorOnText()
        {
            var cassette = TestUtils.GetCassette("test_regex_censor_on_text");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            const string pattern = "\\bCopyright \\(c\\)";
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor the pattern
                        new RegexCensorElement(pattern, false),
                    }),
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetRawDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var textData = await fakeDataService.GetRawData();

            Assert.IsNotNull(textData);

            // censored pattern should no longer exist, and censor string should exist
            Assert.IsFalse(Regex.IsMatch(textData, pattern));
            Assert.IsTrue(textData.Contains(censorString));
        }

        /// <summary>
        ///     Test that we can mix and match censor elements
        /// </summary>
        [TestMethod]
        public async Task TestMixAndMatchCensorElements()
        {
            var cassette = TestUtils.GetCassette("test_mix_and_match_censor_elements");
            cassette.Erase(); // Erase cassette before recording

            // set up advanced settings
            var censorString = Guid.NewGuid().ToString(); // generate random string, high chance of not being in original data
            var advancedSettings = new AdvancedSettings
            {
                Censors = new Censors(censorString).CensorBodyElements(
                    new List<CensorElement>
                    {
                        // censor the word "label"
                        new TextCensorElement("label", false),
                        // censor the value of the "heading" key
                        new KeyCensorElement("heading", false), 
                        // censor any value that looks like a date stamp
                        new RegexCensorElement(@"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}", false),
                    }),
            };

            // record cassette with advanced settings first
            var client = HttpClients.NewHttpClient(cassette, Mode.Record, advancedSettings);
            var fakeDataService = new FakeDataService(client);
            var _ = await fakeDataService.GetXmlDataRawResponse();

            // now replay cassette
            client = HttpClients.NewHttpClient(cassette, Mode.Replay, advancedSettings);
            fakeDataService = new FakeDataService(client);
            var xmlData = await fakeDataService.GetXmlData();

            // check that the xml data was censored
            Assert.IsNotNull(xmlData);
            var xmlDocument = new XmlDocument();
            xmlDocument.LoadXml(xmlData);

            // word "my-label" should be censored
            // for testing purposes, we know this exists as the "label" property of the "heading" node
            var nodes = xmlDocument.SelectNodes("//heading");
            Assert.IsNotNull(nodes);
            foreach (XmlNode node in nodes)
            {
                Assert.AreEqual(censorString, node.Attributes["label"].Value);
            }

            // whole value of "heading" node should be censored
            nodes = xmlDocument.SelectNodes("//heading");
            Assert.IsNotNull(nodes);
            foreach (XmlNode node in nodes)
            {
                Assert.AreEqual(censorString, node.InnerText);
            }

            // all values that look like date stamps should be censored
            // for testing purposes, we know this is stored in the "date" node
            nodes = xmlDocument.SelectNodes("//date");
            Assert.IsNotNull(nodes);
            foreach (XmlNode node in nodes)
            {
                Assert.AreEqual(censorString, node.InnerText);
            }
        }

        [TestMethod]
        public async Task TestNonStringCensorKeyElements()
        {
            var cassette = TestUtils.GetCassette("test_non_string_censor_elements");
            cassette.Erase(); // Erase cassette before recording

            const string censorString = "censored-by-test";
            const int intToCensor = 123456;
            var dateToCensor = new DateTime(2020, 1, 1, 12, 0, 0);
            var booleanToCensor = true;
            var bodyObject = new
            {
                number = intToCensor,
                date = dateToCensor,
                boolean = booleanToCensor,
            };
            var body = Serialization.ConvertObjectToJson(bodyObject);
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Json;

            var bodyCensors = new List<KeyCensorElement>
            {
                new KeyCensorElement("number", false),
                new KeyCensorElement("date", false),
                new KeyCensorElement("boolean", false),
            };
            var censors = new Censors(censorString).CensorBodyElements(bodyCensors);

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual("{\"number\":\"censored-by-test\",\"date\":\"censored-by-test\",\"boolean\":\"censored-by-test\"}", result);
        }

        [TestMethod]
        public async Task TestNonStringCensorTextElements()
        {
            var cassette = TestUtils.GetCassette("test_non_string_censor_text_elements");
            cassette.Erase(); // Erase cassette before recording

            const string censorString = "censored-by-test";
            const int intToCensor = 123456;
            var dateToCensor = new DateTime(2020, 1, 1, 12, 0, 0);
            var booleanToCensor = true;
            var bodyObject = new
            {
                number = intToCensor,
                date = dateToCensor,
                boolean = booleanToCensor,
            };
            var body = Serialization.ConvertObjectToJson(bodyObject);
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Json;

            var bodyCensors = new List<TextCensorElement>
            {
                new TextCensorElement(intToCensor, false),
                new TextCensorElement(dateToCensor, false),
                new TextCensorElement(booleanToCensor, false),
            };
            var censors = new Censors(censorString).CensorBodyElements(bodyCensors);

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual(
                "{\"number\":\"censored-by-test\",\"date\":\"censored-by-test\",\"boolean\":\"censored-by-test\"}",
                result);
        }

        [TestMethod]
        public async Task TestNonStringCensorRegexElements()
        {
            var cassette = TestUtils.GetCassette("test_non_string_censor_regex_elements");
            cassette.Erase(); // Erase cassette before recording

            const string censorString = "censored-by-test";
            const int intToCensor = 123456;
            var booleanToCensor = true;
            var bodyObject = new
            {
                number = intToCensor,
                boolean = booleanToCensor,
            };
            var body = Serialization.ConvertObjectToJson(bodyObject);
            const InternalUtilities.ContentType contentType = InternalUtilities.ContentType.Json;

            var bodyCensors = new List<RegexCensorElement>
            {
                new RegexCensorElement(@"\b123456\b", false),
                // Date-to-string serialization is inconsistent, so excluding from test
                new RegexCensorElement(@"\btrue\b", false),
            };
            var censors = new Censors(censorString).CensorBodyElements(bodyCensors);

            var result = censors.ApplyBodyParametersCensors(body, contentType);

            Assert.AreEqual(
                "{\"number\":\"censored-by-test\",\"boolean\":\"censored-by-test\"}",
                result);
        }

        private static string CensorBody(string body, params CensorElement[] elements)
        {
            var censors = new Censors().CensorBodyElements(elements);
            return censors.ApplyBodyParametersCensors(body, InternalUtilities.ContentTypeExtensions.DetermineContentType(body));
        }

        [TestMethod]
        [DataRow("token=SecretValue", "token=*****")]
        [DataRow("token=secretvalue", "token=*****")]
        [DataRow("SECRETVALUE and secretvalue", "***** and *****")]
        public void TestTextCensorCaseInsensitive(string body, string expected)
        {
            Assert.AreEqual(expected, CensorBody(body, new TextCensorElement("SecretValue", false)));
        }

        [TestMethod]
        public void TestTextCensorTreatsValueAndReplacementLiterally()
        {
            var censors = new Censors("$0").CensorBodyElements(new[] { new TextCensorElement("a.b", false) });

            Assert.AreEqual("$0 axb", censors.ApplyBodyParametersCensors("A.B axb", InternalUtilities.ContentType.Text));
        }

        /// <summary>
        ///     Test KeyCensorElement works on bodies that can't be parsed as JSON or XML
        /// </summary>
        [TestMethod]
        [DataRow("a=1&client_secret=abc123&b=2", "a=1&client_secret=*****&b=2")] // form data
        [DataRow("client_secret_hint=abc123", "client_secret_hint=abc123")] // different key
        [DataRow("{\"client_secret\":\"abc123\"}\n{\"client_secret\": \"abc\\\"123\"}", "{\"client_secret\":\"*****\"}\n{\"client_secret\": \"*****\"}")] // NDJSON
        [DataRow("{\"client_secret\":\"abc12", "{\"client_secret\":\"*****\"")] // truncated JSON
        [DataRow("{\"client_secret\":123,\"a\":", "{\"client_secret\":\"*****\",\"a\":")] // truncated JSON, not a string
        [DataRow("<html><a href=\"/?client_secret=abc123\">x</a><client_secret id=\"1\">abc123</client_secret></html>", "<html><a href=\"/?client_secret=*****\">x</a><client_secret id=\"1\">*****</client_secret></html>")]
        public void TestKeyCensorOnUnstructuredBody(string body, string expected)
        {
            Assert.AreEqual(expected, CensorBody(body, new KeyCensorElement("client_secret", false)));
        }

        [TestMethod]
        public void TestKeyCensorOnFormDataWithEncodedKey()
        {
            Assert.AreEqual("card%5Bnumber%5D=*****&x=1", CensorBody("card%5Bnumber%5D=4242&x=1", new KeyCensorElement("card[number]", false)));
        }

        /// <summary>
        ///     Test values that are not stored under a key are censored
        /// </summary>
        [TestMethod]
        [DataRow("[\"abc123\",\"other\",1]", "[\"*****\",\"other\",1]")]
        [DataRow("\"abc123\"", "\"*****\"")]
        [DataRow("\"other\"", "\"other\"")]
        public void TestCensorJsonValuesWithoutKeys(string body, string expected)
        {
            Assert.AreEqual(expected, CensorBody(body, new TextCensorElement("abc123", true)));
            Assert.AreEqual(expected, CensorBody(body, new RegexCensorElement("^abc\\d+$", true)));
        }

        /// <summary>
        ///     Test that a pattern that takes too long to evaluate censors the data rather than letting it through
        /// </summary>
        [TestMethod]
        public void TestRegexCensorTimeoutCensorsValue()
        {
            var slowPattern = new RegexCensorElement(@"^(\w|\w\w)+$", true);
            var slowValue = new string('a', 60) + "!";

            Assert.AreEqual("{\"a\":\"*****\",\"b\":\"!\"}", CensorBody($"{{\"a\":\"{slowValue}\",\"b\":\"!\"}}", slowPattern));
            Assert.AreEqual("*****", CensorBody(slowValue, slowPattern));
        }

        // Test credentials are assembled at runtime so they don't trigger secret scanners
        private static readonly string[] Secrets =
        {
            "EZ" + "AK" + new string('a', 54),
            "EZ" + "TK" + new string('b', 54),
            "AK" + "IA" + new string('A', 16),
            "gh" + "p_" + new string('a', 36),
            "github" + "_pat_" + new string('a', 82),
            "AI" + "za" + new string('a', 35),
            "xo" + "xb-" + new string('1', 12),
            "sk" + "_live_" + new string('a', 24),
            "ey" + "J" + new string('a', 20) + ".ey" + "J" + new string('b', 20) + "." + new string('c', 20),
            "Bearer " + new string('a', 20),
            "Basic " + new string('a', 20) + "==",
            "-----BEGIN RSA " + "PRIVATE KEY-----\nabc\n-----END RSA " + "PRIVATE KEY-----",
        };

        [TestMethod]
        public void TestSecretCensor()
        {
            foreach (var secret in Secrets)
            {
                // only the secret is censored, not the elements it is nested in
                var body = Serialization.ConvertObjectToJson(new { id = "shp_123", nested = new { a = secret, b = new[] { secret, "x" } } });
                Assert.AreEqual("{\"id\":\"shp_123\",\"nested\":{\"a\":\"*****\",\"b\":[\"*****\",\"x\"]}}", CensorBody(body, new SecretCensorElement()), secret);

                Assert.AreEqual("before ***** after", CensorBody($"before {secret} after", new SecretCensorElement()), secret);
            }
        }

        [TestMethod]
        [DataRow("shp_0a1b2c3d4e5f60718293a4b5c6d7e8f9")]
        [DataRow("9400100109361124030000")]
        [DataRow("https://easypost-files.s3.us-west-2.amazonaws.com/files/postage_label/20241208/e8a1b2c3d4e5f60718293a4b5c6d7e8f9.png")]
        [DataRow("Basic understanding of EasyPost")]
        [DataRow("417 Montgomery Street, 5th Floor")]
        public void TestSecretCensorIgnoresOrdinaryData(string value)
        {
            Assert.AreEqual(value, CensorBody(value, new SecretCensorElement()));
        }

        [TestMethod]
        public void TestDefaultSensitiveCensors()
        {
            var censors = Censors.DefaultSensitive;
            var secret = Secrets[0];

            var headers = censors.ApplyHeaderCensors(new Dictionary<string, string>
            {
                { "Authorization", "a" }, { "Cookie", "a" }, { "Set-Cookie", "a" }, { "X-Api-Key", "a" }, { "X-Other", secret }, { "Accept", "a" }
            });
            CollectionAssert.AreEqual(new[] { "*****", "*****", "*****", "*****", "*****", "a" }, headers.Values.ToArray());

            Assert.AreEqual("https://example.com/?refresh_token=*****&other=*****&a=b", censors.ApplyUrlCensors($"https://example.com/?refresh_token=abc&other={secret}&a=b"));

            Assert.AreEqual("{\"refresh_token\":\"*****\",\"a\":\"b\"}", censors.ApplyBodyParametersCensors("{\"refresh_token\":\"abc\",\"a\":\"b\"}", InternalUtilities.ContentType.Json));
        }
    }
}
