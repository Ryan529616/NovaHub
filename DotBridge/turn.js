// Pure pairing logic, also exercised in Node. Never use the last bubble alone.
(() => {
  // A short shared message that announces work instead of finishing it. It is
  // published too, only later, so the real answer can still arrive first.
  const HOLD=75000
  const note=/(?:^|[^對对就於于給给跟和與与從从讓让])我(?:會|会|先|再|去|來|来|接著|接着|接下來|接下来|馬上|马上|這就|这就|幫你|帮你|現在|现在)(?!說|说|講|讲|看來|看来|選|选|推薦|推荐|建議|建议|覺得|觉得|傾向|倾向|投|認為|认为|同意|支持|優先|优先|避免|年)|正在(?:查|看|找|搜|核對|核对|確認|确认|比較|比较|比對|比对|整理|處理|处理|讀|读|跑|測|测|寫|写|分析)|稍等|等我|(?:查|看|找|搜|核對|確認|比較|比對|整理)(?:一下|一查|一看|一找|一搜|一遍)|\b(?:let me|I(?:'|’)ll|I will|I(?:'|’)m going to|checking|one moment|hang on)\b/i
  const promise=text=>text.length<=160&&note.test(text)
  function match(job, rows) {
    const start = rows.findIndex(r=>r.id===job.anchor)
    if(start<0 || new Set(rows.map(r=>r.id)).size!==rows.length)return {error:'lost'}
    const tail=rows.slice(start+1)
    if(!tail.length||tail[0].pending)return {wait:true}
    const [q,...answers]=tail
    if(q.role!=='me'||q.text!==job.text||job.echo&&job.echo!==q.id)return {error:'overlap'}
    if(answers.some(a=>a.role!=='dot'||a.pending||!a.text?.trim())||answers.length>16)return {error:'overlap'}
    return {echo:q.id,answers:answers.map(a=>({id:a.id,text:a.text,...(a.joined===true?{joined:true}:{})}))}
  }
  function observe(turn, pair, busy, now) {
    if(pair.error)return {error:pair.error}
    if(busy){
      if(turn.quiet && turn.signature && !turn.shared)return {error:'overlap'}
      turn.active=true
      turn.quiet=0
      turn.signature=''
    }
    if(pair.wait)return pair
    if(turn.echo && pair.echo!==turn.echo)return {error:'overlap'}
    turn.echo=pair.echo
    // In a shared turn Dot can post a short research acknowledgement before
    // doing the work, without a visible typing indicator. Do not finish on it
    // at once. A later separate read (manual) no longer has to wait.
    const last=pair.answers.at(-1),more=!!(turn.shared&&last&&promise(last.text))
    if(more&&!turn.manual&&pair.answers.length===1){
      if(turn.held!==last.id){turn.held=last.id;turn.since=now}
      if(now-turn.since<HOLD){
        turn.quiet=0
        turn.signature=''
        return {echo:pair.echo,progress:last}
      }
    }
    if(!pair.answers.length||busy)return {echo:pair.echo}
    if(!turn.active&&!turn.manual)return {echo:pair.echo}
    const signature=JSON.stringify(pair.answers)
    if(signature!==turn.signature){
      if(turn.signature && now-turn.quiet>2500 && !turn.shared)return {error:'overlap'}
      turn.signature=signature
      turn.quiet=now
    }
    return now-turn.quiet<8000?{echo:pair.echo}:more?{...pair,more:true}:pair
  }
  const api={match,observe,promise}
  if(typeof module!=='undefined')module.exports=api
  else globalThis.DotTurn=api
})()
