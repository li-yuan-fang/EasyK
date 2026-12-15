Imports System.Threading
Imports Newtonsoft.Json
Imports CefSharp
Imports EasyK.DLNA.Player
Imports Microsoft.AspNetCore.Http
Imports EasyK.Queue

Public Class EasyK
    Implements IDisposable

    Private Current As EasyKBookRecord = Nothing

    Private ReadOnly QueueManager As QueueManager

    Private ReadOnly OutdatedQueue As New LinkedList(Of EasyKBookRecord)

    Private ReadOnly DLNAServer As DLNAServerProvider

    Private ReadOnly _Player As EasyKPlayer

    Friend ReadOnly Settings As SettingContainer

    Private PushLock As Integer = 0

    ''' <summary>
    ''' 播放器触发暂停事件
    ''' <param name="Type">类型</param>
    ''' </summary>
    Public Event OnPlayerPause(Type As EasyKType)

    ''' <summary>
    ''' 播放器暂停事件
    ''' <param name="Type">类型</param>
    ''' <param name="Paused">已暂停</param>
    ''' </summary>
    Public Event OnPlayerPaused(Type As EasyKType, Paused As Boolean)

    ''' <summary>
    ''' 播放器播放事件
    ''' </summary>
    ''' <param name="Type">类型</param>
    ''' <param name="Content">资源</param>
    Public Event OnPlayerPlay(Type As EasyKType, Content As String)

    ''' <summary>
    ''' 播放器终止事件
    ''' </summary>
    Public Event OnPlayerTerminated()

    ''' <summary>
    ''' 获取二维码管理器
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property QRManager As QRManager

    ''' <summary>
    ''' 获取播放器对象
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property Player As KPlayer
        Get
            Return _Player
        End Get
    End Property

    ''' <summary>
    ''' 获取播放器管理器
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property PlayerManager As KPlayerManager
        Get
            Return _Player
        End Get
    End Property

    ''' <summary>
    ''' 获取或设置公平模式
    ''' </summary>
    ''' <returns></returns>
    Public Property FairnessMode As Boolean
        Get
            Return QueueManager.Mode = QueueProviders.Fairness
        End Get
        Set(value As Boolean)
            Dim DestMode As QueueProviders = If(value, QueueProviders.Fairness, QueueProviders.Standard)

            If QueueManager.Mode <> DestMode Then QueueManager.Mode = DestMode
        End Set
    End Property

    ''' <summary>
    ''' 获取DLNA服务管理器
    ''' </summary>
    ''' <returns></returns>
    Friend ReadOnly Property DLNAManager As DLNAServerManager
        Get
            Return DLNAServer
        End Get
    End Property

    ''' <summary>
    ''' 获取DLNA服务对象
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property DLNAProvider As DLNAServer
        Get
            Return DLNAServer
        End Get
    End Property

    ''' <summary>
    ''' 初始化
    ''' </summary>
    Public Sub New(Settings As SettingContainer)
        Me.Settings = Settings

        '初始化CefSharp
        If Not Cef.IsInitialized Then Cef.Initialize(New CefSetting(Settings))

        '加载DLNA插件
        DLNA.MusicProvider.DLNAMusicProviders.LoadProviders(Settings)

        '加载DLNA服务
        DLNAServer = New DLNAServerProvider(Me, Settings, AddressOf UpdateRecord, AddressOf DLNAAccessCheck)

        '初始化队列管理器
        QueueManager = New QueueManager(Me, Settings)

        '尝试恢复点歌记录
        Load()

        QRManager = New QRManager(Settings)

        _Player = New EasyKPlayer(Me, Settings, QRManager)
        QRManager.GetPlayerForm = Function() PlayerManager.PlayerForm
    End Sub

    'DLNA访问权限检查
    Private Function DLNAAccessCheck(ctx As HttpContext) As Boolean
        If Not Player.IsSetup OrElse Current Is Nothing Then Return False

        If Current.Type <> EasyKType.DLNA Then Return False

        '检测访问者
        If Settings.Settings.DLNA.StrictPermission AndAlso Not String.IsNullOrEmpty(Current.Content) AndAlso
            Current.Content <> ctx.Connection.RemoteIpAddress.ToString() AndAlso
            Not NetUtils.LocalAddresses.Contains(Current.Content) Then

            Logger.Warn("{0} 试图越权访问DLNA服务被拒", ctx.Connection.RemoteIpAddress.ToString())

            Return False
        End If

        Return True
    End Function

    ''' <summary>
    ''' 推进播放进度/切歌
    ''' </summary>
    Public Sub Push()
        Push(False)
    End Sub

    ''' <summary>
    ''' 强制切歌
    ''' </summary>
    ''' <remarks>仅供控制台使用</remarks>
    Public Sub ForcePush()
        Interlocked.Exchange(PushLock, 0)
        Push(True, True)
    End Sub

    ''' <summary>
    ''' 推进播放进度/切歌
    ''' </summary>
    ''' <param name="Manual">手动切歌</param>
    Public Sub Push(Manual As Boolean)
        Push(Manual, False)
    End Sub

    ''' <summary>
    ''' 推进播放进度/切歌
    ''' </summary>
    ''' <param name="Manual">手动切歌</param>
    ''' <param name="Force">强制切歌</param>
    Private Sub Push(Manual As Boolean, Force As Boolean)
        '原子操作 阻止短时多次切歌
        Dim value As Integer = Interlocked.Exchange(PushLock, 1)
        If value <> 0 Then Return

        '检查并处理顶歌锁定状态
        If Current IsNot Nothing AndAlso QueueManager.Blocking AndAlso Not Force AndAlso Manual Then
            '阻止切歌
            Logger.Warn("已拦截非法切歌请求")

            Interlocked.Exchange(PushLock, 0)
            Return
        End If

        '检查是否需要复位
        If Not PlayerManager.IsRunning Then
            Task.Run(Sub()
                         RaiseEvent OnPlayerTerminated()
                         Current = Nothing
                         PlayerManager.Reset()

                         Interlocked.Exchange(PushLock, 0)
                     End Sub)
            Return
        End If

        If Manual AndAlso Current IsNot Nothing Then Player.Alert("切歌", AlertIcon.Push)

        Dim Temp As EasyKBookRecord = QueueManager.Pop()

        '检查是否有下一首
        If Temp Is Nothing Then
            Task.Run(Sub()
                         RaiseEvent OnPlayerTerminated()
                         Current = Nothing

                         Interlocked.Exchange(PushLock, 0)
                     End Sub)
            Return
        End If

        SyncLock OutdatedQueue
            OutdatedQueue.AddFirst(Temp)
        End SyncLock

        Task.Run(Sub()
                     RaiseEvent OnPlayerTerminated()

                     Current = Temp
                     RaiseEvent OnPlayerPlay(Current.Type, Current.Content)

                     Interlocked.Exchange(PushLock, 0)
                 End Sub)

        With Temp
            Logger.Info("开始播放 {0} - {1} (来自 {2})",
                              .Title,
                              .Content.Debug(),
                              .Order)
        End With
    End Sub

    ''' <summary>
    ''' 暂停
    ''' </summary>
    Friend Sub Pause()
        If Current Is Nothing Then Return
        Task.Run(Sub() RaiseEvent OnPlayerPause(Current.Type))
    End Sub

    ''' <summary>
    ''' 触发暂停结果回调
    ''' </summary>
    ''' <param name="Type">播放源类型</param>
    ''' <param name="Paused">已暂停</param>
    Friend Sub TriggerPaused(Type As EasyKType, Paused As Boolean)
        Task.Run(Sub() RaiseEvent OnPlayerPaused(Type, Paused))
    End Sub

    ''' <summary>
    ''' 复位
    ''' </summary>
    ''' <param name="Now">立刻复位</param>
    Public Sub Reset(Now As Boolean)
        If Now Then Current = Nothing
        PlayerManager.Reset()
    End Sub

    ''' <summary>
    ''' 顶歌
    ''' </summary>
    ''' <param name="User">用户名</param>
    ''' <param name="Id">ID</param>
    Public Function SendToTop(User As String, Id As String) As EasyKBookRecord
        Return RankBook(User, Id, 0)
    End Function

    ''' <summary>
    ''' 已点歌曲重排序
    ''' </summary>
    ''' <param name="User">用户名</param>
    ''' <param name="Id">ID</param>
    ''' <param name="Rank">序号</param>
    ''' <returns></returns>
    Public Function RankBook(User As String, Id As String, Rank As Integer) As EasyKBookRecord
        Return QueueManager.Rerank(User, Id, Rank)
    End Function

    ''' <summary>
    ''' 锁定顶歌
    ''' </summary>
    ''' <param name="Id">ID</param>
    ''' <returns></returns>
    Public Function Block(Id As String) As Boolean
        Return QueueManager.Block(Id)
    End Function

    ''' <summary>
    ''' 获取点歌列表
    ''' </summary>
    ''' <returns></returns>
    Public Function GetBookList() As List(Of EasyKBookRecord)
        Return QueueManager.GetQueue()
    End Function

    ''' <summary>
    ''' 获取正在播放
    ''' </summary>
    ''' <returns></returns>
    Public Function GetCurrent() As EasyKBookRecord
        Return Current
    End Function

    ''' <summary>
    ''' 点歌
    ''' </summary>
    ''' <param name="Title">标题</param>
    ''' <param name="Order">点歌人</param>
    ''' <param name="Type">来源</param>
    ''' <param name="Content">内容</param>
    ''' <returns></returns>
    Public Function Book(Title As String, Order As String, Type As EasyKType, Content As String) As String
        Dim Record As New EasyKBookRecord(Title, Order, Type, Content)
        QueueManager.Push(Record)

        If Current Is Nothing Then Push()

        Return Record.Id
    End Function

    ''' <summary>
    ''' 移除歌曲
    ''' </summary>
    ''' <param name="Id">ID</param>
    ''' <returns></returns>
    Public Function Remove(Id As String) As EasyKBookRecord
        Return QueueManager.Remove(Id)
    End Function

    ''' <summary>
    ''' 获取已唱列表
    ''' </summary>
    ''' <returns></returns>
    Public Function GetOutdatedList() As List(Of EasyKBookRecord)
        SyncLock OutdatedQueue
            Return OutdatedQueue.ToList()
        End SyncLock
    End Function

    ''' <summary>
    ''' 重新点歌
    ''' </summary>
    ''' <param name="Id">ID</param>
    ''' <param name="Order">点歌人</param>
    ''' <returns></returns>
    Public Function Reorder(Id As String, Order As String) As String
        SyncLock OutdatedQueue
            For Each Recorder As EasyKBookRecord In OutdatedQueue
                With Recorder
                    If .Id = Id Then
                        Return Book(.Title, Order, .Type, .Content)
                    End If
                End With
            Next
        End SyncLock

        Dim Record = QueueManager.Query(Id)
        If Record IsNot Nothing Then
            With Record
                Return Book(.Title, Order, .Type, .Content)
            End With
        End If

        Return vbNullString
    End Function

    Private Shared Function GetOccupied(Record As EasyKBookRecord) As String
        With Record
            Select Case .Type
                Case EasyKType.Video
                    Return .Content
                Case EasyKType.DLNA
                    If Not .Content.StartsWith("{") Then Return vbNullString

                    Dim MusicBuffer = JsonUtils.SafeDeserializeObject(Of StoredMusic)(.Content)
                    Return If(MusicBuffer IsNot Nothing, MusicBuffer.Resource, vbNullString)
                Case Else
                    Return vbNullString
            End Select
        End With
    End Function

    ''' <summary>
    ''' 获取已占用的缓存文件
    ''' </summary>
    ''' <returns></returns>
    Public Function GetOccupiedFiles() As List(Of String)
        Dim Occupied As New List(Of String)

        For Each Record As EasyKBookRecord In QueueManager.GetQueue()
            Dim o = GetOccupied(Record)
            If Not String.IsNullOrEmpty(o) Then Occupied.Add(o)
        Next

        SyncLock OutdatedQueue
            For Each Record As EasyKBookRecord In OutdatedQueue
                Dim o = GetOccupied(Record)
                If Not String.IsNullOrEmpty(o) Then Occupied.Add(o)
            Next
        End SyncLock

        Return Occupied
    End Function

    ''' <summary>
    ''' 随机排序
    ''' </summary>
    Public Sub Random()
        Random(vbNullString)
    End Sub

    ''' <summary>
    ''' 随机排序
    ''' </summary>
    ''' <param name="User">用户</param>
    Public Sub Random(User As String)
        QueueManager.Random(User)
    End Sub

    ''' <summary>
    ''' 刷新记录
    ''' </summary>
    ''' <param name="Id">ID</param>
    ''' <param name="Content"></param>
    Private Sub UpdateRecord(Id As String, Content As String)
        'DLNA记录更新主要是在缓存完成之后
        '对于未播放过的记录 无需进行更新

        SyncLock OutdatedQueue
            Dim Node As LinkedListNode(Of EasyKBookRecord) = OutdatedQueue.First()
            While Node IsNot Nothing
                If Node.Value.Id.Equals(Id) Then
                    '查找成功
                    Node.Value = New EasyKBookRecord(Node.Value, Content)
                    If Current IsNot Nothing AndAlso Current.Id = Id Then Current = Node.Value

                    Return
                End If

                Node = Node.Next
            End While
        End SyncLock
    End Sub

    ''' <summary>
    ''' 保存点歌记录
    ''' </summary>
    Public Sub Save()
        Dim Saved As New SavedKRecords()

        With Saved
            With .Queue
                For Each Record In QueueManager.GetQueue()
                    .Add(New SavedKRecords.Record(Record))
                Next
            End With

            With .Outdated
                SyncLock OutdatedQueue
                    For Each Record In OutdatedQueue
                        .Add(New SavedKRecords.Record(Record))
                    Next
                End SyncLock
            End With
        End With

        Settings.Settings.SavedList = JsonConvert.SerializeObject(Saved)
    End Sub

    '加载点歌记录
    Private Sub Load()
        If String.IsNullOrEmpty(Settings.Settings.SavedList) Then Return

        Dim Saved As SavedKRecords = JsonUtils.SafeDeserializeObject(Of SavedKRecords)(Settings.Settings.SavedList)
        QueueManager.Load(Saved)

        SyncLock OutdatedQueue
            For Each Record In Saved.Outdated
                Dim r = Record.Recover()
                If r Is Nothing Then
                    Logger.Error("恢复点歌记录时出错 - {0}", Record.ToString())
                    Continue For
                End If

                OutdatedQueue.AddLast(r)
            Next
        End SyncLock

        '清除缓存
        Settings.Settings.SavedList = vbNullString

        Logger.Info("恢复点歌记录完成")
    End Sub

    ''' <summary>
    ''' 销毁资源
    ''' </summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        QRManager.Dispose()

        DLNAServer.Dispose()

        Dim Storage As New CefStorage()
        Cef.GetGlobalCookieManager().VisitAllCookies(Storage)

        _Player.Dispose()

        Storage.Clean()
    End Sub

End Class
