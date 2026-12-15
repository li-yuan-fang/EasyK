Namespace Queue

    Public Interface QueueProvider

        ''' <summary>
        ''' 获取队头记录
        ''' </summary>
        ''' <returns></returns>
        Function Pop() As EasyKBookRecord

        ''' <summary>
        ''' 取出指定ID记录
        ''' </summary>
        ''' <param name="Id">ID</param>
        ''' <returns></returns>
        Function Pick(Id As String) As EasyKBookRecord

        ''' <summary>
        ''' 获取指定ID记录
        ''' </summary>
        ''' <param name="Id">ID</param>
        ''' <returns></returns>
        Function Query(Id As String) As EasyKBookRecord

        ''' <summary>
        ''' 新增记录到队尾
        ''' </summary>
        ''' <param name="Record">记录</param>
        Sub Push(Record As EasyKBookRecord)

        ''' <summary>
        ''' 获取列表
        ''' </summary>
        ''' <returns></returns>
        Function GetQueue() As List(Of EasyKBookRecord)

        ''' <summary>
        ''' 随机排序
        ''' </summary>
        ''' <param name="User">用户</param>
        Sub Random(User As String)

        ''' <summary>
        ''' 重排序
        ''' </summary>
        ''' <param name="User">用户</param>
        ''' <param name="Id">ID</param>
        ''' <param name="Rank">序号</param>
        ''' <param name="Blocked">置顶歌曲</param>
        ''' <returns></returns>
        Function Rerank(User As String, Id As String, Rank As Integer, Blocked As EasyKBookRecord) As EasyKBookRecord

        ''' <summary>
        ''' 加载记录
        ''' </summary>
        ''' <param name="Records">记录</param>
        Sub Load(Records As List(Of EasyKBookRecord))

    End Interface

End Namespace
