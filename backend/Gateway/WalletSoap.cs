using System.Globalization;
using System.Net.Http.Headers;
using System.Security;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Hub36.Common;
using Microsoft.AspNetCore.Http.Extensions;

namespace Hub36.Gateway;

internal static class WalletSoap
{
    private const string Path = "/soap/wallet";
    private const string SoapNamespace = "http://schemas.xmlsoap.org/soap/envelope/";
    private const string WalletNamespace = "urn:36hub:wallet";
    private const string Action = WalletNamespace + "/GetBalance";
    private const string NextActor = "http://schemas.xmlsoap.org/soap/actor/next";
    private const string XmlMediaType = "text/xml; charset=utf-8";
    private const int MaxRequestBytes = 8192;
    private static readonly XNamespace Soap = SoapNamespace;
    private static readonly XNamespace Wallet = WalletNamespace;

    public static void AddWalletSoap(this IServiceCollection services, IConfiguration config)
    {
        services.AddHttpClient("WalletSoap", client =>
        {
            client.BaseAddress = new Uri(Services.Address(config, "Billing") + "/");
            client.Timeout = TimeSpan.FromSeconds(20);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
    }

    public static void MapWalletSoap(this WebApplication app)
    {
        app.MapGet(Path, (HttpRequest request) =>
        {
            string location = UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, Path);
            return Results.Text(Wsdl(SecurityElement.Escape(location)!), XmlMediaType);
        });
        app.MapPost(Path, GetBalance);
        app.MapFallback("/soap/{**rest}", () => Fault(404, "Client", "Không tìm thấy dịch vụ SOAP."));
    }

    private static async Task<IResult> GetBalance(HttpContext context, IHttpClientFactory clients)
    {
        var request = context.Request;
        var cancellation = request.HttpContext.RequestAborted;
        if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var auth) ||
            !auth.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(auth.Parameter))
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
            return Fault(401, "Client", "Vui lòng đăng nhập.");
        }
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var type) ||
            !string.Equals(type.MediaType, "text/xml", StringComparison.OrdinalIgnoreCase))
            return Fault(415, "Client", "Dùng Content-Type: text/xml cho SOAP 1.1.");

        var actions = request.Headers["SOAPAction"];
        if (actions.Count > 0)
        {
            var action = actions[0]?.Trim() ?? "";
            if (action.Length >= 2 && action[0] == '"' && action[^1] == '"')
                action = action[1..^1];
            if (actions.Count != 1 || (action.Length != 0 && action != Action))
                return Fault(500, "Client", "SOAPAction không hợp lệ.");
        }
        if (request.ContentLength > MaxRequestBytes)
            return Fault(413, "Client", "Thông điệp SOAP vượt quá kích thước cho phép.");

        var payload = new byte[MaxRequestBytes + 1];
        int length = await request.Body.ReadAtLeastAsync(payload, payload.Length, false, cancellation);
        if (length > MaxRequestBytes)
            return Fault(413, "Client", "Thông điệp SOAP vượt quá kích thước cho phép.");

        int memberId;
        try
        {
            using var stream = new MemoryStream(payload, 0, length, writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxRequestBytes
            });
            var envelope = XDocument.Load(reader).Root!;
            if (envelope.Name != Soap + "Envelope")
                return Fault(500, "VersionMismatch", "Dùng Envelope SOAP 1.1.");

            var envelopeParts = envelope.Elements().ToArray();
            var body = envelopeParts.LastOrDefault();
            var header = envelopeParts.Length == 2 && envelopeParts[0].Name == Soap + "Header"
                ? envelopeParts[0] : null;
            if (body?.Name != Soap + "Body" || (envelopeParts.Length != 1 && header is null) ||
                HasText(envelope) || HasText(body) || (header is not null && HasText(header)))
                return Fault(500, "Client", "Cấu trúc Envelope hoặc Body không hợp lệ.");

            if (header is not null && header.Elements().Any(element =>
                (string?)element.Attribute(Soap + "mustUnderstand") == "1" &&
                (string?)element.Attribute(Soap + "actor") is null or NextActor))
                return Fault(500, "MustUnderstand", "Không hỗ trợ header SOAP bắt buộc trong yêu cầu.");

            var operations = body?.Elements().ToArray();
            var arguments = operations is [{ Name: var name } operation] &&
                name == Wallet + "GetBalance" && !HasText(operation)
                ? operation.Elements().ToArray() : [];
            if (arguments is not [{ Name: var argumentName, HasElements: false } member] ||
                argumentName != Wallet + "MemberId" ||
                !int.TryParse(member.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out memberId) || memberId <= 0)
                return Fault(500, "Client", "Yêu cầu GetBalance cần mã thành viên nguyên dương.");
        }
        catch (XmlException)
        {
            return Fault(500, "Client", "XML không hợp lệ.");
        }

        using var client = clients.CreateClient("WalletSoap");
        using var read = new HttpRequestMessage(HttpMethod.Get, $"api/wallets/{memberId}");
        read.Headers.Authorization = auth;
        try
        {
            using var response = await client.SendAsync(read, cancellation);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                context.Response.Headers.WWWAuthenticate = "Bearer";
            if (!response.IsSuccessStatusCode)
                return (int)response.StatusCode switch
                {
                    400 or 404 => Fault((int)response.StatusCode, "Client", "Không tìm thấy ví của thành viên."),
                    401 => Fault(401, "Client", "Vui lòng đăng nhập lại."),
                    403 => Fault(403, "Client", "Bạn không có quyền xem ví này."),
                    _ => Fault(502, "Server", "Dịch vụ ví tạm thời không phản hồi.")
                };

            var wallet = await response.Content.ReadFromJsonAsync<WalletView>(cancellation);
            if (wallet?.MemberId != memberId)
                return Fault(502, "Server", "Dịch vụ ví trả dữ liệu không hợp lệ.");
            return Envelope(new XElement(Wallet + "GetBalanceResponse",
                new XElement(Wallet + "MemberId", wallet.MemberId),
                new XElement(Wallet + "Balance", wallet.Balance)));
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return Fault(504, "Server", "Dịch vụ ví phản hồi quá chậm.");
        }
        catch (Exception error) when (error is HttpRequestException or JsonException)
        {
            return Fault(502, "Server", "Không thể nhận dữ liệu từ dịch vụ ví.");
        }
    }

    private static bool HasText(XElement element) =>
        element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value));

    private static IResult Fault(int status, string code, string message) =>
        Envelope(new XElement(Soap + "Fault",
            new XElement("faultcode", "soap:" + code), new XElement("faultstring", message)), status);

    private static IResult Envelope(XElement content, int status = 200) =>
        Results.Text(new XElement(Soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soap", Soap),
                new XAttribute(XNamespace.Xmlns + "w", Wallet), new XElement(Soap + "Body", content))
            .ToString(SaveOptions.DisableFormatting), XmlMediaType, statusCode: status);

    private static string Wsdl(string location) => $$"""
        <?xml version="1.0" encoding="utf-8"?>
        <wsdl:definitions name="WalletService" targetNamespace="{{WalletNamespace}}"
            xmlns:tns="{{WalletNamespace}}" xmlns:wsdl="http://schemas.xmlsoap.org/wsdl/"
            xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:soap="http://schemas.xmlsoap.org/wsdl/soap/">
          <wsdl:types>
            <xs:schema targetNamespace="{{WalletNamespace}}" elementFormDefault="qualified">
              <xs:element name="GetBalance">
                <xs:complexType><xs:sequence>
                  <xs:element name="MemberId" type="xs:int"/>
                </xs:sequence></xs:complexType>
              </xs:element>
              <xs:element name="GetBalanceResponse">
                <xs:complexType><xs:sequence>
                  <xs:element name="MemberId" type="xs:int"/>
                  <xs:element name="Balance" type="xs:int"/>
                </xs:sequence></xs:complexType>
              </xs:element>
            </xs:schema>
          </wsdl:types>
          <wsdl:message name="GetBalanceRequest"><wsdl:part name="parameters" element="tns:GetBalance"/></wsdl:message>
          <wsdl:message name="GetBalanceReply"><wsdl:part name="parameters" element="tns:GetBalanceResponse"/></wsdl:message>
          <wsdl:portType name="WalletPortType">
            <wsdl:operation name="GetBalance">
              <wsdl:documentation>Đọc số dư ví theo đồng Việt Nam. Gửi Bearer JWT qua HTTP Authorization.</wsdl:documentation>
              <wsdl:input message="tns:GetBalanceRequest"/>
              <wsdl:output message="tns:GetBalanceReply"/>
            </wsdl:operation>
          </wsdl:portType>
          <wsdl:binding name="WalletSoapBinding" type="tns:WalletPortType">
            <soap:binding style="document" transport="http://schemas.xmlsoap.org/soap/http"/>
            <wsdl:operation name="GetBalance">
              <soap:operation soapAction="{{Action}}"/>
              <wsdl:input><soap:body use="literal"/></wsdl:input>
              <wsdl:output><soap:body use="literal"/></wsdl:output>
            </wsdl:operation>
          </wsdl:binding>
          <wsdl:service name="WalletService">
            <wsdl:port name="WalletSoap" binding="tns:WalletSoapBinding">
              <soap:address location="{{location}}"/>
            </wsdl:port>
          </wsdl:service>
        </wsdl:definitions>
        """;

    private sealed record WalletView(int MemberId, int Balance);
}
