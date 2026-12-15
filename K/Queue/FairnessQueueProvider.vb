Namespace Queue

    Public Class FairnessQueueProvider
        Implements QueueProvider

        Private ReadOnly Cached As New List(Of EasyKBookRecord)()

        Private ReadOnly FairRecords As New Dictionary(Of String, LinkedList(Of EasyKBookRecord))()

        Private Sub UpdateCache()
            Cached.Clear()

            Dim Saved As New LinkedList(Of List(Of EasyKBookRecord))()
            For Each v In FairRecords.Values
                Saved.AddLast(New List(Of EasyKBookRecord)(v))
            Next

            While Saved.Count > 1
                Dim Node As LinkedListNode(Of List(Of EasyKBookRecord)) = Saved.First()
                While Node IsNot Nothing
                    Dim IndividualQueue As List(Of EasyKBookRecord) = Node.Value
                    Cached.Add(IndividualQueue(0))
                    IndividualQueue.RemoveAt(0)

                    If IndividualQueue.Count = 0 Then
                        Dim ToRomove As LinkedListNode(Of List(Of EasyKBookRecord)) = Node
                        Node = Node.Next
                        Saved.Remove(ToRomove)
                    Else
                        Node = Node.Next
                    End If
                End While
            End While

            If Saved.Count > 0 Then Cached.AddRange(Saved.First().Value)
        End Sub

        Public Sub Push(Record As EasyKBookRecord) Implements QueueProvider.Push
            SyncLock Cached
                With FairRecords
                    If Not .ContainsKey(Record.Order) Then .Add(Record.Order, New LinkedList(Of EasyKBookRecord)())

                    .Item(Record.Order).AddLast(Record)
                End With

                UpdateCache()
            End SyncLock
        End Sub

        Public Sub Random(User As String) Implements QueueProvider.Random
            SyncLock Cached
                If Not FairRecords.ContainsKey(User) Then Return

                Dim IndividualQueue As LinkedList(Of EasyKBookRecord) = FairRecords(User)
                With IndividualQueue
                    If .Count = 0 Then Return

                    Dim Rnd As New Random()
                    Dim Saved As New List(Of EasyKBookRecord)(IndividualQueue)
                    '使用 Fisher-Yates 洗牌算法进行随机排序
                    For i As Integer = Saved.Count - 1 To 1 Step -1
                        Dim j As Integer = Rnd.Next(i + 1)
                        ' 交换元素
                        Dim temp As EasyKBookRecord = Saved(i)
                        Saved(i) = Saved(j)
                        Saved(j) = temp
                    Next

                    .Clear()
                    For Each Record In Saved
                        .AddLast(Record)
                    Next
                End With

                UpdateCache()
            End SyncLock
        End Sub

        Public Sub Load(Records As List(Of EasyKBookRecord)) Implements QueueProvider.Load
            SyncLock Cached
                With FairRecords
                    .Clear()

                    For Each Record In Records
                        If Not .ContainsKey(Record.Order) Then .Add(Record.Order, New LinkedList(Of EasyKBookRecord)())

                        .Item(Record.Order).AddLast(Record)
                    Next
                End With

                UpdateCache()
            End SyncLock
        End Sub

        Public Function Pop() As EasyKBookRecord Implements QueueProvider.Pop
            SyncLock Cached
                With Cached
                    If .Count = 0 Then Return Nothing

                    Dim Record As EasyKBookRecord = .Item(0)
                    .RemoveAt(0)

                    Return Record
                End With
            End SyncLock
        End Function

        Public Function Pick(Id As String) As EasyKBookRecord Implements QueueProvider.Pick
            SyncLock Cached
                For Each Record In Cached
                    With Record
                        If .Id <> Id Then Continue For

                        Dim IndividualQueue As LinkedList(Of EasyKBookRecord) = FairRecords(.Order)
                        Dim Node As LinkedListNode(Of EasyKBookRecord) = IndividualQueue.First()
                        While Node IsNot Nothing
                            If Node.Value.Id.Equals(Id) Then
                                IndividualQueue.Remove(Node)
                                UpdateCache()

                                Return Node.Value
                            End If

                            Node = Node.Next
                        End While
                    End With
                Next
            End SyncLock

            Return Nothing
        End Function

        Public Function Query(Id As String) As EasyKBookRecord Implements QueueProvider.Query
            SyncLock Cached
                For Each Record In Cached
                    If Record.Id = Id Then Return Record
                Next
            End SyncLock

            Return Nothing
        End Function

        Public Function GetQueue() As List(Of EasyKBookRecord) Implements QueueProvider.GetQueue
            SyncLock Cached
                Return New List(Of EasyKBookRecord)(Cached)
            End SyncLock
        End Function

        Public Function Rerank(User As String, Id As String, Rank As Integer, Blocked As EasyKBookRecord) As EasyKBookRecord Implements QueueProvider.Rerank
            '前端暂时不实现隐藏非本人歌曲的功能
            '暂时主要靠后端过滤和转换
            If Blocked IsNot Nothing Then Rank -= 1

            SyncLock Cached
                If Rank > 0 Then
                    Dim Counter As Integer = 0
                    Dim Dest As Integer = Math.Min(Rank - 1, Cached.Count - 1)
                    Dim i As Integer = 0
                    While i <= Dest
                        If Cached(i).Id = Id Then
                            Dest += 1
                        Else
                            If Cached(i).Order = User Then Counter += 1
                        End If

                        i += 1
                    End While

                    Rank = Counter
                End If

                Dim IndividualQueue As LinkedList(Of EasyKBookRecord) = FairRecords(User)

                Dim Node As LinkedListNode(Of EasyKBookRecord) = IndividualQueue.First()
                While Node IsNot Nothing
                    If Node.Value.Id.Equals(Id) Then
                        '查找成功
                        IndividualQueue.Remove(Node)

                        If Rank <= 0 Then
                            '直接置顶
                            IndividualQueue.AddFirst(Node)
                        Else
                            '查找插入点
                            Dim Head As LinkedListNode(Of EasyKBookRecord) = IndividualQueue.First()
                            Dim i As Integer = 1
                            While Head IsNot Nothing AndAlso i < Rank
                                Head = Head.Next
                                i += 1
                            End While

                            If Head Is Nothing Then
                                IndividualQueue.AddLast(Node)
                            Else
                                IndividualQueue.AddAfter(Head, Node)
                            End If
                        End If

                        UpdateCache()
                        Return Node.Value
                    End If

                    Node = Node.Next
                End While
            End SyncLock

            Return Nothing
        End Function

    End Class

End Namespace
