Namespace Queue

    Public Class StandardQueueProvider
        Implements QueueProvider

        Private ReadOnly Queue As New LinkedList(Of EasyKBookRecord)()

        Private ReadOnly K As EasyK

        Private ReadOnly Settings As SettingContainer

        Public Sub New(K As EasyK, Settings As SettingContainer)
            Me.K = K
            Me.Settings = Settings
        End Sub

        Public Sub Push(Record As EasyKBookRecord) Implements QueueProvider.Push
            SyncLock Queue
                Queue.AddLast(Record)
            End SyncLock
        End Sub

        Public Sub Random(User As String) Implements QueueProvider.Random
            If Settings.Settings.BalancedBookRandom Then
                RandomBalanced()
            Else
                RandomCommon()
            End If
        End Sub

        '随机排序
        Private Sub RandomCommon()
            Dim Rnd As New Random()

            SyncLock Queue
                Dim Saved As New List(Of EasyKBookRecord)(Queue)
                '使用 Fisher-Yates 洗牌算法进行随机排序
                For i As Integer = Saved.Count - 1 To 1 Step -1
                    Dim j As Integer = Rnd.Next(i + 1)
                    ' 交换元素
                    Dim temp As EasyKBookRecord = Saved(i)
                    Saved(i) = Saved(j)
                    Saved(j) = temp
                Next

                Queue.Clear()
                For Each s In Saved
                    Queue.AddLast(s)
                Next
            End SyncLock
        End Sub

        '平衡随机排序
        Private Sub RandomBalanced()
            Dim Current = K.GetCurrent()
            Dim First As String = If(Current IsNot Nothing, Current.Order, vbNullString)
            Dim Pool As New Dictionary(Of String, List(Of EasyKBookRecord))

            SyncLock Queue
                '创建剩余池
                For Each Record As EasyKBookRecord In Queue
                    With Record
                        If Pool.ContainsKey(.Order) Then
                            Pool(.Order).Add(Record)
                        Else
                            Pool.Add(.Order, New List(Of EasyKBookRecord)({Record}))
                        End If
                    End With
                Next

                Queue.Clear()
                For Each Record As EasyKBookRecord In RandomBalanced(Pool, First)
                    Queue.AddLast(Record)
                Next
            End SyncLock
        End Sub

        '平衡随机排序
        Private Function RandomBalanced(Pool As Dictionary(Of String, List(Of EasyKBookRecord)),
                                    AvoidFirst As String) As List(Of EasyKBookRecord)
            Dim Rnd As New Random()
            Dim Members As New List(Of String)(Pool.Keys)
            Dim Result As New List(Of EasyKBookRecord)

            '查找第一个元素
            If Not String.IsNullOrEmpty(AvoidFirst) AndAlso Members.Contains(AvoidFirst) Then
                Members.Remove(AvoidFirst)

                Dim Record As EasyKBookRecord = RandomBanlancedPick(Rnd, Pool, Members)
                If Record IsNot Nothing Then Result.Add(Record)

                Members.Add(AvoidFirst)
            End If

            '常规遍历
            While Members.Count > 0
                Dim Record As EasyKBookRecord = RandomBanlancedPick(Rnd, Pool, Members)
                If Record IsNot Nothing Then Result.Add(Record)
            End While

            '深度搜索
            With Result
                If .Count > 0 Then
                    .AddRange(RandomBalanced(Pool, .Last().Order))
                End If
            End With

            Return Result
        End Function

        '随机提取一条记录
        Private Function RandomBanlancedPick(Rnd As Random,
                                         Pool As Dictionary(Of String, List(Of EasyKBookRecord)),
                                         Members As List(Of String)) As EasyKBookRecord
            '随机选出点歌人
            If Members.Count <= 0 Then Return Nothing

            Dim MemberIndex As Integer = Rnd.Next(Members.Count)
            Dim Member As String = Members(MemberIndex)
            Members.RemoveAt(MemberIndex)

            '随机选歌
            If Not Pool.ContainsKey(Member) Then Return Nothing

            Dim Count As Integer = Pool(Member).Count
            If Count <= 0 Then Return Nothing

            '检查是否需要随机选取指定成员的歌曲
            Dim RecordIndex As Integer = Rnd.Next(Count)

            Dim Record As EasyKBookRecord = Pool(Member)(RecordIndex)
            Pool(Member).RemoveAt(RecordIndex)

            Return Record
        End Function

        Public Function Rerank(User As String, Id As String, Rank As Integer, Blocked As EasyKBookRecord) As EasyKBookRecord Implements QueueProvider.Rerank
            If Blocked IsNot Nothing Then Rank -= 1

            SyncLock Queue
                Dim Node As LinkedListNode(Of EasyKBookRecord) = Queue.First()
                While Node IsNot Nothing
                    If Node.Value.Id.Equals(Id) Then
                        '查找成功
                        Queue.Remove(Node)

                        If Rank <= 0 Then
                            '直接置顶
                            Queue.AddFirst(Node)
                        Else
                            '查找插入点
                            Dim Head As LinkedListNode(Of EasyKBookRecord) = Queue.First()
                            Dim i As Integer = 1
                            While Head IsNot Nothing AndAlso i < Rank
                                Head = Head.Next
                                i += 1
                            End While

                            If Head Is Nothing Then
                                Queue.AddLast(Node)
                            Else
                                Queue.AddAfter(Head, Node)
                            End If
                        End If

                        Return Node.Value
                    End If

                    Node = Node.Next
                End While
            End SyncLock

            Return Nothing
        End Function

        Public Sub Load(Records As List(Of EasyKBookRecord)) Implements QueueProvider.Load
            SyncLock Queue
                With Queue
                    .Clear()

                    Dim Target As List(Of EasyKBookRecord)
                    If Settings.Settings.RankByTimeOnStandardQueueLoad Then
                        Target = New List(Of EasyKBookRecord)(Records)
                        Target.Sort(Function(x, y) Convert.ToInt64(x.Id, 16).CompareTo(Convert.ToInt64(y.Id, 16)))
                    Else
                        Target = Records
                    End If

                    For Each Record As EasyKBookRecord In Target
                        .AddLast(Record)
                    Next
                End With
            End SyncLock
        End Sub

        Public Function Pop() As EasyKBookRecord Implements QueueProvider.Pop
            SyncLock Queue
                With Queue
                    If .Count = 0 Then Return Nothing

                    Dim Record As EasyKBookRecord = .First.Value
                    .RemoveFirst()
                    Return Record
                End With
            End SyncLock
        End Function

        Public Function Pick(Id As String) As EasyKBookRecord Implements QueueProvider.Pick
            SyncLock Queue
                Dim Node As LinkedListNode(Of EasyKBookRecord) = Queue.First()
                While Node IsNot Nothing
                    If Node.Value.Id.Equals(Id) Then
                        Queue.Remove(Node)
                        Return Node.Value
                    End If

                    Node = Node.Next
                End While
            End SyncLock

            Return Nothing
        End Function

        Public Function GetQueue() As List(Of EasyKBookRecord) Implements QueueProvider.GetQueue
            SyncLock Queue
                Return New List(Of EasyKBookRecord)(Queue)
            End SyncLock
        End Function

        Public Function Query(Id As String) As EasyKBookRecord Implements QueueProvider.Query
            SyncLock Queue
                Dim Node As LinkedListNode(Of EasyKBookRecord) = Queue.First()
                While Node IsNot Nothing
                    If Node.Value.Id.Equals(Id) Then
                        Return Node.Value
                    End If

                    Node = Node.Next
                End While
            End SyncLock

            Return Nothing
        End Function

    End Class

End Namespace
