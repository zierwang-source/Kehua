"""One-time local migration. Run with the old containers available and MeetingDesk closed."""
import argparse,base64,hashlib,json,os,sqlite3,subprocess,urllib.parse,urllib.request
from pathlib import Path
p=argparse.ArgumentParser()
p.add_argument('exe',type=Path)
p.add_argument('--keys',action='store_true')
args=p.parse_args()
home=Path(os.environ.get('MEETING_HOME',Path(os.environ['LOCALAPPDATA'])/'MeetingDesk/Data'))
db=home/'meetings.db'
def run(mode,data=None):
 subprocess.run([str(args.exe.resolve()),mode],input=data,check=True)
def read(query):
 raw=subprocess.check_output(['docker','exec','interview-postgres','psql','-XAt','-v','ON_ERROR_STOP=1','-U','postgres','-d','interview_guide','-c',"select coalesce(json_agg(t),'[]') from ("+query+") t"])
 return json.loads(raw)
if args.keys:
 from cryptography.hazmat.primitives.ciphers.aead import AESGCM
 raw=subprocess.check_output(['docker','exec','interview-app','printenv','APP_AI_CONFIG_ENCRYPTION_KEY']).strip()
 try:key=base64.b64decode(raw,validate=True)
 except ValueError:key=b''
 aes=AESGCM(key if len(key)==32 else hashlib.sha256(raw).digest())
 cfg={}
 for row in read("select id,api_key_ciphertext,api_key_nonce,base_url,embedding_model,model from llm_provider_config where id in ('dashscope','deepseek')"):
  secret=aes.decrypt(base64.b64decode(row['api_key_nonce']),base64.b64decode(row['api_key_ciphertext']),None).decode()
  if row['id']=='dashscope':cfg.update(Qwen=secret,host=urllib.parse.urlparse(row['base_url']).hostname,embedding=row['embedding_model'])
  else:cfg.update(DeepSeek=secret,chat=row['model'])
 if not cfg.get('Qwen') or not cfg.get('DeepSeek'):raise SystemExit('Provider settings incomplete')
run('--check')
con=sqlite3.connect(db)
con.execute('pragma foreign_keys=on')
if con.execute('select count(*) from meetings').fetchone()[0]:raise SystemExit('Destination is not empty. No overwrite.')
if args.keys:run('--import-settings',json.dumps(cfg).encode())
meet=read('select id,title,transcript,created_at,duration,version,audio_key from sales_meeting order by id')
qa=read('select id,meeting_id,version,status,content,index_state,embedding::text as vector from sales_answer order by id')
with con:
 for m in meet:
  name=None
  if m['audio_key']:
   name='audio-'+str(m['id'])+Path(m['audio_key']).suffix
   urllib.request.urlretrieve('http://127.0.0.1:18080/api/meetings/'+str(m['id'])+'/audio',home/name)
  con.execute('insert into meetings(id,title,transcript,createdAt,duration,version,file) values(?,?,?,?,?,?,?)',(*[m[k] for k in ['id','title','transcript','created_at','duration','version']],name))
 for a in qa:
  con.execute('insert into answers(id,meetingId,version,status,content,indexState,vector) values(?,?,?,?,?,?,?)',tuple(a[k] for k in ['id','meeting_id','version','status','content','index_state','vector']))
 if con.execute('select id,meetingId,version,status,content,indexState,vector from answers order by id').fetchall()!=[tuple(a[k] for k in ['id','meeting_id','version','status','content','index_state','vector']) for a in qa]:raise ValueError('QA mismatch')
 if con.execute('select id,title,transcript from meetings order by id').fetchall()!=[(m['id'],m['title'],m['transcript']) for m in meet]:raise ValueError('Transcript mismatch')
 if con.execute('pragma integrity_check').fetchone()!=('ok',):raise ValueError('SQLite integrity failure')
con.close()
run('--check')
print((home/'check.json').read_text())

