const {DatabaseSync}=require('node:sqlite'),fs=require('node:fs');
const db=new DatabaseSync(':memory:');
const code=['Services/Store.cs','Services/Medicines.cs','Services/MedicineImport.cs','Services/Operations.cs','Services/Purchasing.cs','Services/CustomerCredit.cs','Services/SyncSchema.cs','Services/SyncQueue.cs',...fs.readdirSync('Views').filter(x=>x.endsWith('.cs')).map(x=>'Views/'+x)].map(x=>fs.readFileSync(x,'utf8')).join('\n');
for(const m of code.matchAll(/Exec\(@"(\s*create table[^"]+)"/g))db.exec(m[1].replace(/insert into sync_state[^;]+;/,''));
let count=0;
for(const m of code.matchAll(/"((?:select |insert |update |delete |pragma )[^"]+)"/ig)){
 // Dynamic trigger fragments are executed by SyncTests against SQLite.
 if(m[1].includes('{')||m[1].endsWith(') ')||m[1].endsWith('(')||!m[1].match(/ from | into | set |pragma /i))continue;
 try{db.prepare(m[1]);count++}catch(e){console.log(m[1],e.message);process.exitCode=1}
}
console.log(count,'statements prepared');
