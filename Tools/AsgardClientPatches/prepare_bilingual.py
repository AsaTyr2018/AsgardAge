"""Prepare EN/DE display data and remove CN fallback from an exported current client DB.

Run against the CURRENT patched archive export to preserve all gameplay/zone fixes.
Only referenced localized display fields/columns are changed. Client assets stay out of Git.
"""
import argparse,hashlib,json,re,shutil,sqlite3,struct
from contextlib import closing
from pathlib import Path
from lua51_chunk import Chunk

CJK=re.compile(r'[\u3000-\u9fff\uac00-\ud7af]')
HAN=re.compile(r'[\u3400-\u9fff]')

def clean(value):return value if value and not CJK.search(value) else ''
def quote(value):return '"'+value.replace('"','""')+'"'
def sha(path):
    with open(path,'rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()

def verify_gameplay(source,target):
    with closing(sqlite3.connect(source.resolve().as_uri()+'?mode=ro',uri=True)) as db:
        db.execute('ATTACH DATABASE ? AS candidate',(target.resolve().as_uri()+'?mode=ro',))
        def schema(prefix):return dict(db.execute("SELECT name,sql FROM "+prefix+".sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'"))
        tables=schema('main')
        if tables!=schema('candidate'):raise ValueError('Database schema changed')
        fields={}
        for table,column in db.execute('SELECT DISTINCT tbl_name,tbl_column_name FROM localized_texts'):fields.setdefault(table,set()).add(column)
        for table in tables:
            columns={r[1]:r[2].upper() for r in db.execute('PRAGMA main.table_info('+quote(table)+')')}
            skip={'ko','en_us','de','zh_cn','zh_tw'} if table=='localized_texts' else fields.get(table,set())
            if any(k in columns and not any(t in columns[k] for t in ('CHAR','TEXT','CLOB')) for k in skip):raise ValueError('Non-text localization reference')
            counts=[db.execute('SELECT COUNT(*) FROM '+prefix+'.'+quote(table)).fetchone()[0] for prefix in ('main','candidate')]
            if counts[0]!=counts[1]:raise ValueError('Row count changed: '+table)
            columns=[k for k in columns if k not in skip]
            if not columns:continue
            names=','.join(quote(k) for k in columns)
            for first,second in [('main','candidate'),('candidate','main')]:
                diff=db.execute('SELECT 1 FROM (SELECT '+names+' FROM '+first+'.'+quote(table)+' EXCEPT SELECT '+names+' FROM '+second+'.'+quote(table)+') LIMIT 1').fetchone()
                if diff:raise ValueError('Gameplay data changed: '+table)
        return dict(tablesChecked=len(tables),nonDisplayGameplayDifferences=0,schemaAndRowCountsUnchanged=True)

def database(source,target):
    if target.exists():raise FileExistsError(target)
    shutil.copy2(source,target)
    db=sqlite3.connect(target);db.row_factory=sqlite3.Row
    rows=list(db.execute('SELECT id,tbl_name,tbl_column_name,idx,en_us,de,ko,zh_cn,zh_tw FROM localized_texts'))
    schemas={name:{r[1]:r[2].upper() for r in db.execute('PRAGMA table_info('+quote(name)+')')} for name, in db.execute("SELECT name FROM sqlite_master WHERE type='table'")}
    groups={};localized=[];fallbacks=0;native_de=0;empty_rows=0
    for row in rows:
        table,column,ident=row['tbl_name'],row['tbl_column_name'],row['idx']
        en=clean(row['en_us']);de=clean(row['de']);base_text=''
        if not en:
            # Use a readable existing Latin display value before an explicit missing-text marker.
            if table in schemas and column in schemas[table] and 'id' in schemas[table]:
                base=db.execute('SELECT '+quote(column)+' FROM '+quote(table)+' WHERE id=?',(ident,)).fetchone()
                base_text=base[0] if base and isinstance(base[0],str) else ''
                en=clean(base_text)
            if not en and (base_text or any(row[k] for k in ('en_us','de','ko','zh_cn','zh_tw'))):
                en=f'[English text unavailable: {table}.{column} #{ident}]';fallbacks+=1
        if de:native_de+=1
        de=de or en
        if not en and not de:empty_rows+=1
        localized.append((en,de,row['id']))
        if table in schemas and column in schemas[table] and 'id' in schemas[table] and any(t in schemas[table][column] for t in ('CHAR','TEXT','CLOB')):
            groups.setdefault((table,column),[]).append((en,ident))
    with db:
        db.executemany('UPDATE localized_texts SET en_us=?,de=?,ko=NULL,zh_cn=NULL,zh_tw=NULL WHERE id=?',localized)
        for (table,column),values in groups.items():db.executemany('UPDATE '+quote(table)+' SET '+quote(column)+'=? WHERE id=?',values)
    if db.execute('PRAGMA integrity_check').fetchone()[0]!='ok':raise ValueError('Database integrity failed')
    assert db.execute('SELECT COUNT(*) FROM localized_texts WHERE zh_cn IS NOT NULL OR zh_tw IS NOT NULL OR ko IS NOT NULL').fetchone()[0]==0
    assert not any(CJK.search(value) for row in db.execute('SELECT en_us,de FROM localized_texts') for value in row if value)
    db.close()
    return dict(localizedRows=len(rows),nativeGermanRows=native_de,explicitEnglishFallbacks=fallbacks,emptyDisplayRowsPreserved=empty_rows,sourceSha256=sha(source),outputSha256=sha(target))

def rewrite_chunk(data,replacements):
    chunk=Chunk(data);result=data;changed=0
    for start,end,value in sorted(chunk.string_spans,reverse=True):
        if value is None:continue
        try:text=value.decode('utf-8')
        except UnicodeError:continue
        replacement=replacements.get(text)
        if replacement is None:continue
        encoded=replacement.encode('utf-8')
        result=result[:start]+struct.pack('<Q',len(encoded)+1)+encoded+b'\0'+result[end:];changed+=1
    updated=Chunk(result)
    def verify(before,after):
        assert before.code==after.code and (before.upvalues,before.parameters,before.max_stack)==(after.upvalues,after.parameters,after.max_stack)
        assert len(before.constants)==len(after.constants) and len(before.children)==len(after.children)
        for a,b in zip(before.constants,after.constants):
            if not isinstance(a,bytes):assert a==b
        for a,b in zip(before.children,after.children):verify(a,b)
    verify(chunk.root,updated.root)
    return result,changed

def archive_export(source,output):
    """Prepare a writer manifest from selected CURRENT game_pak entries."""
    output.mkdir(parents=True,exist_ok=False)
    mapping=json.loads(Path(__file__).with_name('display_texts.en.json').read_text(encoding='utf-8'))
    manifest=[];changed_strings=0;unknown=[]
    def add(entry,original,replacement):
        filename=str(len(manifest))+'.bin';(output/filename).write_bytes(replacement)
        manifest.append(dict(Entry=entry,OriginalSha256=hashlib.sha256(original).hexdigest(),
            PatchedSha256=hashlib.sha256(replacement).hexdigest(),File=filename))
    for path in sorted((source/'game/scriptsbin64/x2ui').rglob('*.alb')):
        name=path.relative_to(source).as_posix()
        if '/dev/' in name or '/locale/' in name and path.name not in ('en_us.alb','de.alb','layout_set.alb'):continue
        original=path.read_bytes();chunk=Chunk(original);replacements=dict(mapping)
        for _,_,value in chunk.string_spans:
            if not value:continue
            try:text=value.decode('utf-8')
            except UnicodeError:continue
            if not HAN.search(text):continue
            if name.endswith('/components/dialog/handle_task.alb') and text.startswith('\u9002\u9f84\u63d0\u793a\n\n'):
                replacements[text]='Private community edition. Sign in with your community account. No publisher registration or real-money purchase is required.'
            elif text not in replacements:unknown.append(name)
        updated,count=rewrite_chunk(original,replacements)
        if count:add(name,original,updated);changed_strings+=count
    if unknown:raise ValueError('Unreviewed active CN constants in: '+', '.join(sorted(set(unknown))))
    for name in ('game/config/locale_system.cfg','game/config64/locale_system.cfg'):
        original=(source/name).read_bytes()
        add(name,original,b'-- Community display defaults; user settings may select en_us or de.\r\nlocale = "en_us"\r\nsys_font_path = ""\r\nsys_font_size = 12\r\nsys_text_encoding = "utf-8"\r\n')
    original=source/'game/db/compact.sqlite3';target=output/'compact.sqlite3'
    report=database(original,target)
    report['gameplayVerification']=verify_gameplay(original,target)
    manifest.append(dict(Entry='game/db/compact.sqlite3',OriginalSha256=report['sourceSha256'],PatchedSha256=report['outputSha256'],File=target.name))
    report.update(entries=len(manifest),changedDisplayConstants=changed_strings,activeCnStringsUnmapped=0)
    (output/'manifest.json').write_text(json.dumps(manifest,indent=2),encoding='utf-8')
    (output/'report.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    return report

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--archive-export',action='store_true');p.add_argument('source');p.add_argument('output')
    a=p.parse_args();output=Path(a.output)
    if a.archive_export:report=archive_export(Path(a.source),output)
    else:
        output.mkdir(parents=True,exist_ok=False);report=database(Path(a.source),output/'compact.sqlite3')
        (output/'report.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    print(json.dumps(report))
