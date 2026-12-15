"""Run against an isolated --test instance with no provider keys."""
import os,json,io,zipfile,urllib.request,urllib.error
from xml.etree import ElementTree as ET
base=os.environ['MEETING_TEST_URL']+'api/'
def call(path,method='GET',body=None,raw=False):
 data=body if isinstance(body,bytes) else json.dumps(body).encode() if body is not None else None
 req=urllib.request.Request(base+path,data,{'Content-Type':'application/octet-stream' if isinstance(body,bytes) else 'application/json'},method=method)
 with urllib.request.urlopen(req,timeout=10) as r:return r.read() if raw else json.load(r)
assert not call('settings')['qwen']
doc=io.BytesIO()
with zipfile.ZipFile(doc,'w') as z:z.writestr('word/document.xml','<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:p><w:t>测试原文</w:t></w:p></w:document>')
assert call('meetings/parse?name=sample.docx','POST',doc.getvalue())=='测试原文'
d=call('meetings','POST',dict(title='本地测试',transcript='第一行\n第二行'))
m='meetings/'+str(d['meeting']['id'])
try:
 d=call(m,'PUT',dict(**d['meeting'],transcript=d['transcript']))
 a=dict(status='APPROVED',content=dict(question='如何回访',answer='先确认补货周期',evidence=[1,2]))
 a=call(m+'/answers','PUT',dict(changes=[a]))['answers'][0]
 assert a in call('meetings/library')
 a['status']='DRAFT'
 call(m+'/answers','PUT',dict(changes=[a]))
 assert all(r['id']!=a['id'] for r in call('meetings/library'))
 try:call(m+'/answers','PUT',dict(changes=[a]))
 except urllib.error.HTTPError as e:assert e.code==400
 else:raise AssertionError('stale edit accepted')
 with zipfile.ZipFile(io.BytesIO(call(m+'/excel',raw=True))) as z:
  for name in z.namelist():ET.fromstring(z.read(name))
  assert '先确认补货周期' in z.read('xl/worksheets/sheet1.xml').decode()
 book=call(m+'/excel',raw=True)
 preview=call('import/replace/preview','POST',book)
 assert preview['update']==1 and preview['draft']==1
 assert call(m)['answers'][0]['version']==a['version']+1
 apply='import/replace/apply/'+preview['hash']
 assert call(apply,'POST',book)['done']
 try:call(apply,'POST',book)
 except urllib.error.HTTPError as e:assert e.code==400
 else:raise AssertionError('stale preview accepted')
 assert call('import/append/preview','POST',book)['skip']==1
 theme=call('theme')
 try:
  for i in range(6):
   assert call('theme','POST',dict(id=i))==call('theme')==i
 finally:call('theme','POST',dict(id=theme))
 print('Excel preview, replace, stale rejection, duplicate, six themes OK')
 call(m+'/audio?name=test.wav','POST',b'RIFFtest')
 assert call(m+'/audio',raw=True)==b'RIFFtest'
 print('DOCX, review, concurrency, export, audio OK')
finally:call(m,'DELETE')

