Imports System.Windows.Forms
Imports Microsoft.AspNetCore.Http
Imports Newtonsoft.Json
Imports EasyK.KWeb.Serializable
Imports EasyK.KWeb.Upload
Imports HttpMethod = Microsoft.AspNetCore.Server.Kestrel.Core.Internal.Http.HttpMethod
Imports EasyK.KWeb.State

Public Class KWebCore
    Implements IDisposable

    Private Enum ServerErrorHandler
        None
        BannedHyperV
        SearchPort
    End Enum

    Private Const APIPrefix As String = "/api"

    '检测 B站点歌 和 上传视频 的Content
    Private Shared ReadOnly ContentRegex As New Text.RegularExpressions.Regex("^(?:((?:BV[1-9A-HJ-NP-Za-km-z]+)|(?:av[0-9]+))(?:\/?(?:\?(?:(?:p=\d+)|(?:t=[\d.]+)|(?:p=\d+&t=[\d.]+)|(?:t=[\d.]+&p=\d+)))?)?)|(?:[a-z\d]+)$")

    Private ReadOnly K As EasyK

    Private WithEvents Server As WebServer

    Private ReadOnly Uploader As UploadManager

    Private ReadOnly StateManager As StateManager

    Private ReadOnly Settings As SettingContainer

    Private Handler As ServerErrorHandler

    ''' <summary>
    ''' 发生无法处理的错误
    ''' </summary>
    Public Event OnUncaughtError()

    ''' <summary>
    ''' 初始化
    ''' </summary>
    ''' <param name="K"></param>
    ''' <param name="Settings">配置容器</param>
    Public Sub New(K As EasyK, Settings As SettingContainer)
        Me.K = K
        Me.Settings = Settings

        WebStartup.WebRoot = IO.Path.Combine(Application.StartupPath, "wwwroot")
        WebStartup.Register(Me, Settings, APIPrefix)

        Uploader = New UploadManager(Settings)
        StateManager = New StateManager(K, Settings)

        Handler = ServerErrorHandler.None
        Server = New WebServer(Settings.Settings.Web.Port, Settings.Settings.DebugMode)
        AddHandler Server.OnErrorTrigger, AddressOf OnServerError
    End Sub

    '自动处理服务器错误
    Private Sub OnServerError(Exceptions As Exception())
        For Each e In Exceptions
            If (e.GetType() = GetType(Net.Sockets.SocketException) AndAlso e.HResult = -2147467259) OrElse
                (e.GetType() = GetType(IO.IOException) AndAlso e.HResult = -2146232800) Then
                '端口绑定错误
                If Settings.Settings.Web.AutoDebug Then
                    HandleServerSocketError()
                    Return
                Else
                    Logger.Warn("服务器错误自动除错已关闭 无法自动除错")
                End If
            End If

            Logger.Error("服务器错误 #{0}: {1}(0x{2})", e.GetType().FullName, e.Message, e.HResult.ToString("x2"))
        Next

        Logger.Error("检测到无法处理的服务器错误 需要人工介入处理")
        RaiseEvent OnUncaughtError()
    End Sub

    ''' <summary>
    ''' 重启HTTP服务器
    ''' </summary>
    Public Sub RestartServer()
        RemoveHandler Server.OnErrorTrigger, AddressOf OnServerError
        Server.Dispose()
        Server = New WebServer(Settings.Settings.Web.Port, Settings.Settings.DebugMode)
        AddHandler Server.OnErrorTrigger, AddressOf OnServerError
    End Sub

    '处理端口占用错误
    Private Sub HandleServerSocketError()
        RemoveHandler Server.OnErrorTrigger, AddressOf OnServerError

        Select Case Handler
            Case ServerErrorHandler.None
                Logger.Warn("HTTP服务器端口被占用")
                Logger.Info("正在尝试调整Hyper-V端口占用...")

                '调整Hyper-V端口占用
                Shell("netsh int ipv4 set dynamic tcp start=49152 num=16384", AppWinStyle.Hide, True)
                Shell("netsh int ipv4 set dynamic tcp start=49152 num=16384", AppWinStyle.Hide, True)

                Logger.Info("Hyper-V端口占用调整完成")
                Logger.Info("正在尝试重启WinNAT服务...")

                '重启WinNAT服务
                Shell("net stop winnat", AppWinStyle.Hide, True)
                Shell("net start winnat", AppWinStyle.Hide, True)

                Logger.Info("重启WinNAT服务完成")
                Logger.Info("正在尝试重启HTTP服务端...")

                '更新进度
                Handler = ServerErrorHandler.BannedHyperV

                '重启服务器
                RestartServer()
            Case ServerErrorHandler.BannedHyperV
                Logger.Warn("HTTP服务器端口仍被占用")
                Logger.Info("正在尝试自动查找可用端口...")

                Dim Used = NetUtils.GetUsedTcpPorts()
                With Settings.Settings.Web
                    For i = .AutoPortMin To .AutoPortMax
                        If Not Used.Contains(i) Then
                            '更新配置
                            .Port = i

                            '更新进度
                            Handler = ServerErrorHandler.SearchPort

                            Logger.Info("HTTP服务器端口更改为 {0}", i)
                            Logger.Info("正在尝试重启HTTP服务端...")

                            '重启服务器
                            RestartServer()

                            Return
                        End If
                    Next
                End With

                Logger.Error("未在配置的范围内找到可用端口")
                Logger.Error("无法处理服务器错误 需要人工介入处理")
                RaiseEvent OnUncaughtError()
            Case Else
                Logger.Error("无法处理服务器错误 需要人工介入处理")
                RaiseEvent OnUncaughtError()
        End Select
    End Sub

    ''' <summary>
    ''' 获取已占用的缓存文件
    ''' </summary>
    ''' <returns></returns>
    Public Function GetOccupiedFiles() As List(Of String)
        Return Uploader.GetOccupiedFiles()
    End Function

    ''' <summary>
    ''' 销毁资源
    ''' </summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        With Server
            RemoveHandler .OnErrorTrigger, AddressOf OnServerError
            .Dispose()
        End With

        Uploader.Dispose()
        StateManager.Dispose()
    End Sub

    Private Shared Sub UpdateUserName(ByRef User As String, ctx As HttpContext)
        If String.IsNullOrWhiteSpace(User) Then User = $"未知用户({ctx.Connection.RemoteIpAddress})"
    End Sub

    <WebApi("/list", HttpMethod.Get)>
    Private Function List(ctx As HttpContext) As Task
        Return WebStartup.RespondJson(ctx, $"{{""list"":{JsonConvert.SerializeObject(K.GetBookList())}}}")
    End Function

    <WebApi("/rank", HttpMethod.Post)>
    Private Function Rank(ctx As HttpContext) As Task
        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim Req As RequestRank = JsonUtils.SafeDeserializeObject(Of RequestRank)(Request)
        If Req Is Nothing OrElse String.IsNullOrEmpty(Req.Id) Then _
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)

        Dim User As String = ctx.Request.Cookies.Item("name")
        UpdateUserName(User, ctx)

        With Req
            Dim Result As EasyKBookRecord = K.RankBook(User, .Id, .Rank)
            If Result IsNot Nothing Then
                If .Rank <= 0 Then
                    Logger.Info("{0}> 对 {1} 执行顶歌", User, $"{Result.Title}(来自:{Result.Order})")
                Else
                    Logger.Info("{0}> 将 {1} 的播放次序调整为 #{2}", User, $"{Result.Title}(来自:{Result.Order})", .Rank + 1)
                End If

                Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status204NoContent)
            Else
                Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status422UnprocessableEntity)
            End If
        End With
    End Function

    <WebApi("/push", HttpMethod.Get)>
    Private Function Push(ctx As HttpContext) As Task
        Dim User As String = ctx.Request.Cookies.Item("name")
        UpdateUserName(User, ctx)

        With K
            Dim Current = .GetCurrent()

            .Push(True)

            If Current Is Nothing Then
                Logger.Warn("{0}> 尝试执行切歌 但当前无播放源", User)
            Else
                With Current
                    Logger.Info("{0}> 对 {1} 执行切歌", User, $"{ .Title}(来自:{ .Order})")
                End With
            End If
        End With

        Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status204NoContent)
    End Function

    <WebApi("/pause", HttpMethod.Get)>
    Private Function Pause(ctx As HttpContext) As Task
        K.Player.Pause()
        Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status204NoContent)
    End Function

    <WebApi("/remove", HttpMethod.Post)>
    Private Function Remove(ctx As HttpContext) As Task
        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim Id As RequestId = JsonUtils.SafeDeserializeObject(Of RequestId)(Request)
        If Id Is Nothing OrElse String.IsNullOrEmpty(Id.Id) Then _
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)

        Dim User As String = ctx.Request.Cookies.Item("name")
        UpdateUserName(User, ctx)

        Dim Result = K.Remove(Id.Id)

        If Result IsNot Nothing Then
            With Result
                Logger.Info("{0}> 移除了歌曲 {1}(来自:{2})", User, .Title, .Order)
            End With

            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status204NoContent)
        Else
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status422UnprocessableEntity)
        End If
    End Function

    <WebApi("/random", HttpMethod.Get)>
    Private Function Random(ctx As HttpContext) As Task
        Dim User As String = ctx.Request.Cookies.Item("name")
        UpdateUserName(User, ctx)

        K.Random(User)
        Logger.Info("{0} 执行了随机排序", User)

        Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status204NoContent)
    End Function

    <WebApi("/replay", HttpMethod.Get)>
    Private Function Replay(ctx As HttpContext) As Task
        With K.Player
            .Position = 0F
            .Play()
            .Alert("重唱", AlertIcon.Replay)
        End With
        Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status204NoContent)
    End Function

    <WebApi("/outdated", HttpMethod.Get)>
    Private Function Outdated(ctx As HttpContext) As Task
        Return WebStartup.RespondJson(ctx, $"{{""list"":{JsonConvert.SerializeObject(K.GetOutdatedList())}}}")
    End Function

    <WebApi("/reorder", HttpMethod.Post)>
    Private Function Reorder(ctx As HttpContext) As Task
        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim Id As RequestId = JsonUtils.SafeDeserializeObject(Of RequestId)(Request)
        If Id Is Nothing OrElse String.IsNullOrEmpty(Id.Id) Then _
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)

        Dim Order As String = ctx.Request.Cookies.Item("name")
        UpdateUserName(Order, ctx)

        Dim NewId As String = K.Reorder(Id.Id, Order)
        If Not String.IsNullOrEmpty(NewId) Then
            Return WebStartup.RespondJson(ctx, $"{{""id"":""{NewId}""}}")
        Else
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status422UnprocessableEntity)
        End If
    End Function

    <WebApi("/book", HttpMethod.Post)>
    Private Function Book(ctx As HttpContext) As Task
        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim Booking As RequestBook = JsonUtils.SafeDeserializeObject(Of RequestBook)(Request)
        If Booking Is Nothing OrElse Not [Enum].IsDefined(GetType(EasyKType), Booking.Type) OrElse
            String.IsNullOrWhiteSpace(Booking.Title) OrElse
            (Not ContentRegex.IsMatch(Booking.Content) AndAlso Booking.Type <> EasyKType.DLNA) Then
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)
        End If

        Dim Order As String = ctx.Request.Cookies.Item("name")
        Uploader.FreeSession(Order)

        UpdateUserName(Order, ctx)

        With Booking
            Dim NewId As String = K.Book(.Title, Order, DirectCast(.Type, EasyKType), If(.Type = EasyKType.DLNA, ctx.Connection.RemoteIpAddress.ToString(), .Content))
            Return WebStartup.RespondJson(ctx, $"{{""id"":""{NewId}""}}")
        End With
    End Function

    <WebApi("/upload")>
    Private Function Upload(ctx As HttpContext) As Task
        Return Uploader.Progress(ctx)
    End Function

    '生成面板信息
    Private Function GeneratePanelResult() As String
        Dim PanelResult As New Dictionary(Of String, Object)(Settings.Settings.PluginCommon)

        With PanelResult
            .Add("volume", K.Player.Volume)
            If Settings.Settings.Audio.AllowAccompaniment Then .Add("accompaniment", K.Player.Accompaniment)

            .Add("intersect", K.DLNAProvider.LyricIntersect)

            .Add("offset", K.DLNAProvider.LyricOffset)
            .Add("contrast", K.DLNAProvider.LyricContrast)

            .Add("fairness", K.FairnessMode)
            .Add("allow_remote_fairness", Settings.Settings.AllowRemoteFairness)

            If Settings.Settings.AllowRemoteQR Then .Add("qrcode", K.QRManager.IsQRCodeShown())
        End With

        Return JsonConvert.SerializeObject(PanelResult)
    End Function

    <WebApi("/panel")>
    Private Function Panel(ctx As HttpContext) As Task
        Select Case ctx.Request.Method.ToUpper()
            Case "GET"
                Return WebStartup.RespondJson(ctx, GeneratePanelResult())
            Case "POST"
                Dim Request As String = WebStartup.GetRequestBody(ctx)

                Dim p As RequestPanel = JsonUtils.SafeDeserializeObject(Of RequestPanel)(Request)
                If p Is Nothing Then Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)

                Select Case p.Id.ToLower()
                    Case "volume"
                        '更改音量
                        Try
                            K.Player.Volume = Double.Parse(p.Value)
                        Catch
                            Logger.Debug("HTTP服务端收到错误的音量 - {0}", p.Value)
                        End Try
                    Case "accompaniment"
                        '更改伴唱状态
                        Try
                            K.Player.Accompaniment = Boolean.Parse(p.Value)
                        Catch
                            Logger.Debug("HTTP服务端收到错误的伴唱状态 - {0}", p.Value)
                        End Try
                    Case "offset"
                        '更改歌词偏移
                        Try
                            K.DLNAProvider.LyricOffset = Double.Parse(p.Value)
                        Catch
                            Logger.Debug("HTTP服务端收到错误的歌词偏移 - {0}", p.Value)
                        End Try
                    Case "contrast"
                        '更改歌词对比度
                        Try
                            K.DLNAProvider.LyricContrast = Double.Parse(p.Value)
                        Catch
                            Logger.Debug("HTTP服务端收到错误的歌词对比度 - {0}", p.Value)
                        End Try
                    Case "intersect"
                        '更改歌词交错
                        Try
                            K.DLNAProvider.LyricIntersect = Boolean.Parse(p.Value)
                        Catch
                            Logger.Debug("HTTP服务端收到错误的歌词交错 - {0}", p.Value)
                        End Try
                    Case "qrcode"
                        '更改二维码显示状态
                        If Settings.Settings.AllowRemoteQR Then
                            Try
                                With K
                                    If Boolean.Parse(p.Value) Then
                                        .QRManager.ShowQRCode(Not .Player.IsSetup)
                                    Else
                                        .QRManager.CloseQRCode()
                                    End If
                                End With
                            Catch
                                Logger.Debug("HTTP服务端收到错误的二维码状态 - {0}", p.Value)
                            End Try
                        End If
                    Case "fairness"
                        '更改公平模式开关
                        With Settings.Settings
                            If .AllowRemoteFairness Then
                                Try
                                    Dim Fairness As Boolean = Boolean.Parse(p.Value)
                                    K.FairnessMode = Fairness
                                Catch
                                    Console.WriteLine("HTTP服务端收到错误的公平模式状态 - {0}", p.Value)
                                End Try
                            End If
                        End With
                    Case Else
                        If Settings.Settings.PluginCommon.ContainsKey(p.Id) Then
                            '更新插件配置
                            Settings.Settings.PluginCommon(p.Id) = p.Value
                            DLNA.MusicProvider.DLNAMusicProviders.TryUpdateSettings()

                            K.DLNAProvider.RefreshLyrics()
                        Else
                            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)
                        End If
                End Select

                Return WebStartup.RespondJson(ctx, GeneratePanelResult())
        End Select

        Return WebStartup.RespondStatusOnly(ctx)
    End Function

    <WebApi("/volume", HttpMethod.Post)>
    Private Function Volume(ctx As HttpContext) As Task
        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim p As RequestVolume = JsonUtils.SafeDeserializeObject(Of RequestVolume)(Request)
        If p Is Nothing Then Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)

        K.Player.Volume = p.Volume

        Return WebStartup.RespondJson(ctx, $"{{""value"":{K.Player.Volume}}}")
    End Function

    <WebApi("/seek", HttpMethod.Post)>
    Private Function Seek(ctx As HttpContext) As Task
        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim SeekPos As RequestSeek = JsonUtils.SafeDeserializeObject(Of RequestSeek)(Request)
        If SeekPos Is Nothing OrElse SeekPos.Position < 0F OrElse SeekPos.Position > 1.0F Then _
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)

        If K.GetCurrent() Is Nothing Then Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status403Forbidden)
        K.Player.Position = SeekPos.Position

        Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status204NoContent)
    End Function

    <WebApi("/state", HttpMethod.Get)>
    Private Function State(ctx As HttpContext) As Task
        Return StateManager.WebHandler(ctx)
    End Function

    <WebApi("/debug", HttpMethod.Post)>
    Private Function Debug(ctx As HttpContext) As Task
        If Not Settings.Settings.DebugMode Then Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status404NotFound)

        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim Logs As RequestDebug = JsonUtils.SafeDeserializeObject(Of RequestDebug)(Request)
        If Logs Is Nothing Then Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)

        For Each l In Logs.GetLogs()
            Logger.Debug("[Web] {0}> {1}", l.Item1, l.Item2)
        Next

        Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status200OK)
    End Function

    <WebApi("/bili", HttpMethod.Post)>
    Private Function ParseBili(ctx As HttpContext) As Task
        Dim Request As String = WebStartup.GetRequestBody(ctx)

        Dim BiliShare As RequestBili = JsonUtils.SafeDeserializeObject(Of RequestBili)(Request)
        If BiliShare Is Nothing OrElse String.IsNullOrEmpty(BiliShare.Shared) Then
            Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status400BadRequest)
        End If

        Dim Parsed = BiliUtils.ParseShare(BiliShare.Shared)
        If Parsed Is Nothing Then Return WebStartup.RespondStatusOnly(ctx, StatusCodes.Status406NotAcceptable)

        Return WebStartup.RespondJson(ctx, JsonConvert.SerializeObject(Parsed))
    End Function

End Class
