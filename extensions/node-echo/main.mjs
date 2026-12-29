// Single JSON-RPC request. This worker has no dependencies beyond Node.js.
let data=''
process.stdin.setEncoding('utf8')
for await(const chunk of process.stdin)data+=chunk
const {id,method,params}=JSON.parse(data)
if(method!=='agent.reply')throw Error('Unsupported operation')
console.log(JSON.stringify({jsonrpc:'2.0',id,result:{text:params.text}}))
