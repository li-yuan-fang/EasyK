Imports System.Windows.Forms
Imports Newtonsoft.Json

<Serializable>
Public Class KSettings

    ''' <summary>
    ''' Debug模式
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("debug")>
    Public Property DebugMode As Boolean = False

    ''' <summary>
    ''' 保存日志
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("save_logs")>
    Public Property SaveLogs As Boolean = True

    ''' <summary>
    ''' 视频缓存目录
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("temp_folder")>
    Public Property TempFolder As String = "temp"

    ''' <summary>
    ''' 保持登录(主要是bilibili)
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("keep_login")>
    Public Property KeepLogin As Boolean = True

    ''' <summary>
    ''' 自动部署参数
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("restore", NullValueHandling:=NullValueHandling.Ignore)>
    Public Property Restore As ScreenUtils.MonitorInfo = Nothing

    ''' <summary>
    ''' 部署后自动显示二维码
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("auto_show_qr")>
    Public Property AutoShowQR As Boolean = True

    ''' <summary>
    ''' 消息提示时长(单位:s)
    ''' </summary>
    ''' <remarks>设置为0可关闭</remarks>
    ''' <returns></returns>
    <JsonProperty("alert_duration")>
    Public Property AlertDuration As Double = 2.5D

    ''' <summary>
    ''' 允许通过点歌界面显示/隐藏二维码
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("allow_remote_qr")>
    Public Property AllowRemoteQR As Boolean = True

    ''' <summary>
    ''' 对随机点歌采用平衡随机算法
    ''' </summary>
    ''' <remarks>平衡随机算法可以避免同一点歌人的歌出现连续排序情况</remarks>
    ''' <returns></returns>
    <JsonProperty("banlanced_book_random")>
    Public Property BalancedBookRandom As Boolean = True


    ''' <summary>
    ''' 允许通过点歌界面开关公平模式
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("allow_remote_fairness")>
    Public Property AllowRemoteFairness As Boolean = False

    ''' <summary>
    ''' 当默认排序模式下加载点歌记录时按时间顺序排序
    ''' </summary>
    ''' <remarks>在关闭公平模式后会恢复点歌的默认排序 但可能会导致先前手动调整的顺序被打乱</remarks>
    ''' <returns></returns>
    <JsonProperty("rank_by_time_on_standard")>
    Public Property RankByTimeOnStandardQueueLoad As Boolean = False

    ''' <summary>
    ''' 安全退出时间(单位:s)
    ''' </summary>
    ''' <remarks>如果退出时超出这个时限 则认为卡死</remarks>
    ''' <returns></returns>
    <JsonProperty("save_exit_time")>
    Public Property SafeExitTime As Double = 30D

    ''' <summary>
    ''' 异步计算设置
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("async")>
    Public Property Async As AsyncSettings = New AsyncSettings()

    ''' <summary>
    ''' 音频设置
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("audio")>
    Public Property Audio As KAudioSetting = New KAudioSetting()

    ''' <summary>
    ''' Web服务器设置
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("web")>
    Public Property Web As KWebSettings = New KWebSettings()

    ''' <summary>
    ''' DLNA设置
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("dlna")>
    Public Property DLNA As DLNASettings = New DLNASettings()

    ''' <summary>
    ''' 插件设置
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("plugins")>
    Public Property Plugins As Dictionary(Of String, String) = New Dictionary(Of String, String)

    ''' <summary>
    ''' 插件通用设置
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("plugin_common")>
    Public Property PluginCommon As Dictionary(Of String, Object) = New Dictionary(Of String, Object) From {
        {"kana", True},             '显示假名
        {"translated", True},       '显示翻译
        {"roma", False}             '显示罗马音
    }

    ''' <summary>
    ''' 点歌缓存
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("saved_list", NullValueHandling:=NullValueHandling.Ignore)>
    Public Property SavedList As String = vbNullString

    ''' <summary>
    ''' 退出时自动清理缓存
    ''' </summary>
    ''' <returns></returns>
    <JsonProperty("clean_exit")>
    Public Property CleanOnExit As Boolean = True

    ''' <summary>
    ''' 创建或打开配置文件
    ''' </summary>
    ''' <returns></returns>
    Public Shared Function CreateSettings() As KSettings
        Dim Path As String = IO.Path.Combine(Application.StartupPath, "configs.json")
        If IO.File.Exists(Path) Then
            Try
                Dim Content As String = IO.File.ReadAllText(Path, Text.Encoding.UTF8)
                Dim Parsed As KSettings = JsonUtils.SafeDeserializeObject(Of KSettings)(Content)
                If Parsed IsNot Nothing Then Return Parsed
            Catch ex As Exception
                If Logger IsNot Nothing Then
                    Logger.Error("读取配置文件失败 - {0}", ex.Message)
                Else
                    Console.WriteLine("读取配置文件失败 - {0}", ex.Message)
                End If
            End Try
        End If

        Return New KSettings()
    End Function

    ''' <summary>
    ''' 保存配置文件
    ''' </summary>
    Public Sub Save()
        Dim Json As String = JsonConvert.SerializeObject(Me, Formatting.Indented)
        Try
            Dim Path As String = IO.Path.Combine(Application.StartupPath, "configs.json")
            IO.File.WriteAllText(Path, Json, Text.Encoding.UTF8)
        Catch ex As Exception
            Logger.Error("保存配置文件失败 - {0}", ex.Message)
        End Try
    End Sub

End Class
