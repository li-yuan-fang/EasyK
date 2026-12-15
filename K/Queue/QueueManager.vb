Namespace Queue

    Public Class QueueManager

        Private ReadOnly K As EasyK

        Private ReadOnly Settings As SettingContainer

        Private ReadOnly QueueLock As New Object()

        Private Blocked As EasyKBookRecord = Nothing

        Private _Blocking As Boolean = False

        Private Provider As QueueProvider

        Private _Mode As QueueProviders

        ''' <summary>
        ''' 获取置顶播放状态
        ''' </summary>
        ''' <returns></returns>
        Public ReadOnly Property Blocking As Boolean
            Get
                Return _Blocking
            End Get
        End Property

        ''' <summary>
        ''' 获取或设置队列模式
        ''' </summary>
        ''' <returns></returns>
        Public Property Mode As QueueProviders
            Get
                Return _Mode
            End Get
            Set(value As QueueProviders)
                _Mode = value
                UpdateQueueProvider()
            End Set
        End Property

        Public Sub New(K As EasyK, Settings As SettingContainer)
            Me.K = K
            Me.Settings = Settings

            _Mode = QueueProviders.Standard
            Provider = New StandardQueueProvider(K, Settings)
        End Sub

        '更新队列模式
        Private Sub UpdateQueueProvider()
            SyncLock QueueLock
                Dim Saved As List(Of EasyKBookRecord) = Provider.GetQueue()

                Select Case Mode
                    Case QueueProviders.Standard
                        Provider = New StandardQueueProvider(K, Settings)
                    Case QueueProviders.Fairness
                        Provider = New FairnessQueueProvider()
                End Select

                Provider.Load(Saved)
            End SyncLock
        End Sub

        ''' <summary>
        ''' 锁定/解锁置顶
        ''' </summary>
        ''' <param name="Id">ID</param>
        ''' <returns></returns>
        Public Function Block(Id As String) As Boolean
            If String.IsNullOrEmpty(Id) Then
                '解锁
                SyncLock QueueLock
                    If Blocked IsNot Nothing Then Provider.Push(Blocked)

                    Blocked = Nothing
                    _Blocking = False
                End SyncLock
            Else
                '锁定
                SyncLock QueueLock
                    Dim Record As EasyKBookRecord = Provider.Pick(Id)
                    If Record Is Nothing Then Return False

                    Blocked = Record
                End SyncLock
            End If

            Return True
        End Function

        ''' <summary>
        ''' 获取下一首
        ''' </summary>
        ''' <returns></returns>
        Public Function Pop() As EasyKBookRecord
            SyncLock QueueLock
                '优先返回置顶记录
                If Blocked IsNot Nothing Then
                    _Blocking = True

                    Dim Record As EasyKBookRecord = Blocked
                    Blocked = Nothing
                    Return Record
                End If

                _Blocking = False
                Return Provider.Pop()
            End SyncLock
        End Function

        ''' <summary>
        ''' 新增记录
        ''' </summary>
        ''' <param name="Record">记录</param>
        Public Sub Push(Record As EasyKBookRecord)
            SyncLock QueueLock
                Provider.Push(Record)
            End SyncLock
        End Sub

        ''' <summary>
        ''' 获取队列
        ''' </summary>
        ''' <returns></returns>
        Public Function GetQueue() As List(Of EasyKBookRecord)
            SyncLock QueueLock
                If Blocked Is Nothing Then Return Provider.GetQueue()

                Dim Queue As New List(Of EasyKBookRecord) From {Blocked}
                Queue.AddRange(Provider.GetQueue())
                Return Queue
            End SyncLock
        End Function

        ''' <summary>
        ''' 随机排序
        ''' </summary>
        ''' <param name="User">用户</param>
        Public Sub Random(User As String)
            SyncLock QueueLock
                Provider.Random(User)
            End SyncLock
        End Sub

        ''' <summary>
        ''' 重排序
        ''' </summary>
        ''' <param name="User">用户</param>
        ''' <param name="Id">ID</param>
        ''' <param name="Rank">序号</param>
        ''' <returns></returns>
        Public Function Rerank(User As String, Id As String, Rank As Integer) As EasyKBookRecord
            SyncLock QueueLock
                If Blocked IsNot Nothing AndAlso Blocked.Id = Id Then Return Nothing

                Return Provider.Rerank(User, Id, Rank, Blocked)
            End SyncLock
        End Function

        ''' <summary>
        ''' 移除记录
        ''' </summary>
        ''' <param name="Id">ID</param>
        ''' <returns></returns>
        Public Function Remove(Id As String) As EasyKBookRecord
            SyncLock QueueLock
                If Blocked IsNot Nothing AndAlso Blocked.Id = Id Then Return Nothing

                Return Provider.Pick(Id)
            End SyncLock
        End Function

        ''' <summary>
        ''' 查询记录
        ''' </summary>
        ''' <param name="Id">ID</param>
        ''' <returns></returns>
        Public Function Query(Id As String) As EasyKBookRecord
            SyncLock QueueLock
                If Blocked IsNot Nothing AndAlso Blocked.Id = Id Then Return Blocked

                Return Provider.Query(Id)
            End SyncLock
        End Function

        ''' <summary>
        ''' 加载队列
        ''' </summary>
        ''' <param name="Saved">保存的记录</param>
        Public Sub Load(Saved As SavedKRecords)
            Dim Records As New List(Of EasyKBookRecord)
            For Each Record In Saved.Queue
                Dim r = Record.Recover()
                If r Is Nothing Then
                    Logger.Error("恢复点歌记录时出错 - {0}", Record.ToString())
                    Continue For
                End If

                Records.Add(r)
            Next

            Provider.Load(Records)
        End Sub

    End Class

End Namespace
