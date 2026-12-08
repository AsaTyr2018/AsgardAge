"""Synthetic localization invariants; no game assets or credentials required."""
import json,sqlite3,tempfile,unittest
from contextlib import closing
from pathlib import Path
from prepare_bilingual import database,verify_gameplay

class BilingualDatabaseTests(unittest.TestCase):
    def test_languages_change_only_display_data_and_retain_gameplay(self):
        with tempfile.TemporaryDirectory() as folder:
            source=Path(folder)/'source.sqlite3';target=Path(folder)/'output.sqlite3'
            with closing(sqlite3.connect(source)) as db:
                db.executescript('''
                    CREATE TABLE items(id INTEGER PRIMARY KEY,name TEXT,price INTEGER,zone INTEGER);
                    CREATE TABLE localized_texts(id INTEGER PRIMARY KEY,tbl_name TEXT,tbl_column_name TEXT,idx INTEGER,en_us TEXT,de TEXT,ko TEXT,zh_cn TEXT,zh_tw TEXT);
                ''')
                db.executemany('INSERT INTO items VALUES(?,?,?,?)',[(1,'나무',42,9),(2,'Readable fallback',7,2),(3,'未知',1,5),(4,'',0,0)])
                db.executemany('INSERT INTO localized_texts VALUES(?,?,?,?,?,?,?,?,?)',[
                    (1,'items','name',1,'Lumber','Holz','나무','木材','木材'),
                    (2,'items','name',2,None,None,'기타','其他','其他'),
                    (3,'items','name',3,None,None,None,'未知','未知'),
                    (4,'items','name',4,None,None,None,None,None)])
                db.commit()
            report=database(source,target)
            with closing(sqlite3.connect(target)) as db:
                self.assertEqual(db.execute('SELECT id,price,zone FROM items ORDER BY id').fetchall(),[(1,42,9),(2,7,2),(3,1,5),(4,0,0)])
                rows=db.execute('SELECT en_us,de,ko,zh_cn,zh_tw FROM localized_texts ORDER BY id').fetchall()
                self.assertEqual(rows[0],('Lumber','Holz',None,None,None))
                self.assertEqual(rows[1],('Readable fallback','Readable fallback',None,None,None))
                self.assertEqual(rows[2][0],'[English text unavailable: items.name #3]')
                self.assertEqual(rows[3][:2],('',''))
                self.assertEqual(db.execute('PRAGMA integrity_check').fetchone()[0],'ok')
            self.assertEqual(report['nativeGermanRows'],1)
            self.assertEqual(report['emptyDisplayRowsPreserved'],1)
            self.assertEqual(verify_gameplay(source,target)['nonDisplayGameplayDifferences'],0)
            with closing(sqlite3.connect(target)) as db:
                db.execute('UPDATE items SET price=999 WHERE id=1');db.commit()
            with self.assertRaises(ValueError):verify_gameplay(source,target)
            self.assertEqual(report['explicitEnglishFallbacks'],1)
            with self.assertRaises(FileExistsError):database(source,target)
            self.assertEqual(json.loads(json.dumps(report))['localizedRows'],4)

if __name__=='__main__':unittest.main()
