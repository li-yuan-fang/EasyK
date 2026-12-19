Imports System.Net.Http
Imports System.Text.RegularExpressions
Imports System.Web
Imports LibVLCSharp.[Shared]
Imports Newtonsoft.Json

Public Class BiliUtils

    <Serializable>
    Public Class BiliVideoParams

        ''' <summary>
        ''' 获取标题
        ''' </summary>
        ''' <returns></returns>
        <JsonProperty("title")>
        Public ReadOnly Property Title As String

        ''' <summary>
        ''' 获取Url参数
        ''' </summary>
        ''' <returns></returns>
        <JsonProperty("params")>
        Public ReadOnly Property Params As BiliUrlParams

        ''' <summary>
        ''' 初始化
        ''' </summary>
        ''' <param name="Title">标题</param>
        ''' <param name="Params">Url参数</param>
        Public Sub New(Title As String, Params As BiliUrlParams)
            Me.Title = Title
            Me.Params = Params
        End Sub

    End Class

    <Serializable>
    Public Class BiliUrlParams

        ''' <summary>
        ''' 获取BV号
        ''' </summary>
        ''' <returns></returns>
        <JsonProperty("bv")>
        Public ReadOnly Property BV As String

        ''' <summary>
        ''' 获取分P号
        ''' </summary>
        ''' <returns></returns>
        <JsonProperty("p")>
        Public ReadOnly Property P As Integer

        ''' <summary>
        ''' 获取开始时间
        ''' </summary>
        ''' <remarks>单位:s</remarks>
        ''' <returns></returns>
        <JsonProperty("start_time")>
        Public ReadOnly Property StartTime As Double

        ''' <summary>
        ''' 初始化
        ''' </summary>
        ''' <param name="BV">BV号</param>
        ''' <param name="P">分P号</param>
        ''' <param name="StartTime">开始时间</param>
        Public Sub New(BV As String, P As Integer, StartTime As Double)
            Me.BV = BV
            Me.P = P
            Me.StartTime = StartTime
        End Sub

    End Class

    <Serializable>
    Private Class ViewResponse

        <Serializable>
        Public Class DataContainer

            <JsonProperty("title")>
            Public Property Title As String

        End Class

        <JsonProperty("code")>
        Public Property Code As Integer

        <JsonProperty("data")>
        Public Property Data As DataContainer

    End Class

    Private Const UserAgent As String = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/146.0.0.0 Safari/537.36"

    Private Const TitleLeft As String = "【"

    Private Const TitleRight As String = "-哔哩哔哩】"

    Private Shared ReadOnly UrlRegex As New Regex("https?:\/\/([\w.-]+)\.([a-zA-Z]{2,})(:\d+)?(\/[^\s]*)?")

    Private Shared ReadOnly StandardUrlRegex As New Regex("^https?:\/\/(?:[a-zA-Z0-9.]+)?bilibili.com\/video\/")

    Private Shared ReadOnly BVAVRegex As New Regex("(?<=/video/)((?:BV[1-9A-HJ-NP-Za-km-z]+)|(?:av[0-9]+))(?=/?)")

    Private Shared ReadOnly BVRegex As New Regex("^BV[1-9A-HJ-NP-Za-km-z]+$")

    Private Shared ReadOnly AVRegex As New Regex("(?<=^av)[0-9]+(?=$)")

    Private Shared Function ParseTitle([Shared] As String) As String
        With [Shared]
            If Not .StartsWith(TitleLeft) OrElse Not .Contains(TitleRight) Then Return vbNullString

            Dim i = .LastIndexOf(TitleRight)
            Return .Substring(1, i - 1)
        End With
    End Function

    Private Shared Function PullTitle(Id As String) As String
        If String.IsNullOrEmpty(Id) Then Return vbNullString

        Dim Param As String
        If BVRegex.IsMatch(Id) Then
            Param = $"bvid={Id}"
        Else
            Dim m = AVRegex.Match(Id)
            If Not m.Success Then Return vbNullString

            Param = $"aid={m.Value}"
        End If

        Using Client As New HttpClient() With {
            .Timeout = TimeSpan.FromSeconds(15)
        }
            Client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent)

            Dim Url As String = $"https://api.bilibili.com/x/web-interface/view?{Param}"
            Using Resp As HttpResponseMessage = Client.GetAsync(Url).Result
                If Not Resp.IsSuccessStatusCode Then Return vbNullString

                Dim Content As String = Resp.Content.ReadAsStringAsync().Result
                Dim Result As ViewResponse = JsonUtils.SafeDeserializeObject(Of ViewResponse)(Content)
                If Result Is Nothing Then Return vbNullString

                If Result.Code <> 0 Then Return vbNullString

                Return Result.Data.Title
            End Using
        End Using
    End Function

    Private Shared Function ResolveShortUrl(shortUrl As String, Optional maxRedirects As Integer = 10) As String
        Dim handler As New HttpClientHandler() With {
            .AllowAutoRedirect = False,
            .UseCookies = True
        }

        ' 使用 Handler 创建 HttpClient，并设置合理的超时和浏览器风格 UA
        Using client As New HttpClient(handler) With {
            .Timeout = TimeSpan.FromSeconds(15)
        }
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent)

            Dim currentUrl As String = shortUrl
            Dim redirectCount As Integer = 0

            While redirectCount < maxRedirects
                ' 使用 GET 而非 HEAD：部分短链接服务对 HEAD 支持不稳定
                Using response As HttpResponseMessage = client.GetAsync(currentUrl, HttpCompletionOption.ResponseHeadersRead).Result

                    Dim statusCode As Integer = CInt(response.StatusCode)

                    ' 302 / 301 / 303 / 307 / 308 均视为重定向
                    If statusCode = 301 OrElse statusCode = 302 OrElse
                       statusCode = 303 OrElse statusCode = 307 OrElse statusCode = 308 Then

                        Dim location As Uri = response.Headers.Location
                        If location Is Nothing Then Return currentUrl

                        If Not location.IsAbsoluteUri Then location = New Uri(New Uri(currentUrl), location)

                        currentUrl = location.AbsoluteUri
                        redirectCount += 1
                    Else
                        ' 非重定向响应，当前 URL 即为最终地址
                        Return currentUrl
                    End If
                End Using
            End While

            ' 超过最大跳转次数，返回最后已知地址
            Return currentUrl
        End Using
    End Function

    ''' <summary>
    ''' 检查是否为标准Url
    ''' </summary>
    ''' <param name="Url"></param>
    ''' <returns></returns>
    Public Shared Function IsStandardUrl(Url As String) As Boolean
        Return StandardUrlRegex.Match(Url).Success
    End Function

    ''' <summary>
    ''' 解析分享信息
    ''' </summary>
    ''' <param name="[Shared]">分享信息</param>
    ''' <returns></returns>
    Public Shared Function ParseShare([Shared] As String) As BiliVideoParams
        Dim Title As String = ParseTitle([Shared])

        Dim m As Match = UrlRegex.Match([Shared])
        If Not m.Success Then Return Nothing

        Dim Url As String = m.Value
        If Not IsStandardUrl(Url) Then
            '解析短链接
            Url = ResolveShortUrl(Url)
        End If

        If Not IsStandardUrl(Url) Then Return Nothing
        Dim Parsed As BiliUrlParams = ParseStandardUrl(Url)
        If Parsed Is Nothing Then Return Nothing

        '重新检查标题
        If String.IsNullOrEmpty(Title) Then Title = PullTitle(Parsed.BV)

        Return New BiliVideoParams(Title, Parsed)
    End Function

    ''' <summary>
    ''' 解析标准Url参数
    ''' </summary>
    ''' <param name="Url">标准Url</param>
    ''' <returns></returns>
    Public Shared Function ParseStandardUrl(Url As String) As BiliUrlParams
        Dim Uri As New Uri(Url)

        '解析BV号
        Dim BVMatch As Match = BVAVRegex.Match(Uri.AbsolutePath)
        If Not BVMatch.Success Then Return Nothing

        '解析参数
        Dim Params = HttpUtility.ParseQueryString(Uri.Query)

        Dim StrP As String = Params("p")
        Dim P As Integer = 1
        If Not String.IsNullOrEmpty(StrP) Then
            Try
                P = Convert.ToUInt32(StrP)
            Catch
            End Try
        End If

        Dim Time As Double = -1D
        Dim StrTime As String

        StrTime = Params("t")
        If Not String.IsNullOrEmpty(StrTime) Then
            Try
                Time = Convert.ToDouble(StrTime)
            Catch
            End Try
        End If

        If Time < 0 Then
            StrTime = Params("start_progress")
            If Not String.IsNullOrEmpty(StrTime) Then
                Try
                    Time = Convert.ToUInt32(StrTime)
                    If Time > 0 Then Time /= 1000D
                Catch
                End Try
            End If
        End If

        If Time < 0 Then Time = 0D

        Return New BiliUrlParams(BVMatch.Value, P, Time)
    End Function

End Class
