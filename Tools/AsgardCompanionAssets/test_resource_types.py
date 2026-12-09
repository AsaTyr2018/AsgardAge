import json
import sqlite3
import tempfile
import unittest
from pathlib import Path
from resource_types import classify, export, map_worlds


class ResourceClassificationTests(unittest.TestCase):
    def test_map_worlds_follow_native_zone_keys_and_continent_ancestry(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "game.sqlite3"
            with sqlite3.connect(path) as db:
                db.executescript("""
                    CREATE TABLE world_groups(id INTEGER,name TEXT,map_target_id INTEGER,map_target_type TEXT);
                    CREATE TABLE zone_groups(id INTEGER,target_id INTEGER);
                    CREATE TABLE zones(id INTEGER,zone_key INTEGER,group_id INTEGER);
                    INSERT INTO world_groups VALUES(2,'main_world',1,'WorldGroup'),
                        (4,'east',2,'WorldGroup'),(7,'garden_world',110,'ZoneGroup');
                    INSERT INTO zone_groups VALUES(9,4),(133,7),(134,7);
                    INSERT INTO zones VALUES(100,196,9),(294,378,133),(297,382,133),(295,379,134);
                """)
            db.close()
            self.assertEqual(map_worlds(path), {"378":"garden_world","382":"garden_world","379":"garden_world"})

    def test_scenery_corpses_and_ambiguous_interactions_are_excluded(self):
        self.assertIsNone(classify(5389, 25, set(), True, True))
        self.assertIsNone(classify(999, 11, {5}, True, True))
        self.assertIsNone(classify(999, 47, {13}, True, True))
        self.assertIsNone(classify(999, 24, {8, 13}, True, True))
        self.assertIsNone(classify(999, 24, {13}, False, True))
        self.assertIsNone(classify(14672, 11, set(), False, False))
        self.assertIsNone(classify(14672, 47, set(), False, True))
        self.assertEqual(classify(123,40,{9},True,True)[:2],("Marine","Special"))

    def test_standard_categories_are_preserved(self):
        for group, category in [(2, "Trees"), (3, "Plants"), (4, "Mining")]:
            self.assertEqual(classify(1, group, set(), False, False), (category, "Standard", ""))

    def test_database_export_uses_professions_loot_and_reviewed_exceptions(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            db = sqlite3.connect(root / "game.sqlite3")
            db.executescript("""
                CREATE TABLE doodad_almighties(id INTEGER,name TEXT,group_id INTEGER);
                CREATE TABLE skills(id INTEGER,actability_group_id INTEGER);
                CREATE TABLE doodad_func_uses(id INTEGER,skill_id INTEGER);
                CREATE TABLE doodad_func_fake_uses(id INTEGER,skill_id INTEGER,fake_skill_id INTEGER);
                CREATE TABLE doodad_func_groups(id INTEGER,doodad_almighty_id INTEGER);
                CREATE TABLE doodad_funcs(doodad_func_group_id INTEGER,actual_func_type TEXT,actual_func_id INTEGER,func_skill_id INTEGER);
                INSERT INTO doodad_almighties VALUES(1671,'Iron Vein',4),(13223,'Mysterious Mineral',11),
                    (14672,'Amaitan Herbs',11),(16304,'Haradium Vein',24),(15145,'Silver Lily',15),
                    (5389,'Construction Sign',25),(999,'Corpse',11);
                INSERT INTO skills VALUES(13986,13),(44400,9),(44456,0);
                INSERT INTO doodad_func_uses VALUES(1,13986),(2,0);
                INSERT INTO doodad_func_fake_uses VALUES(3,44456,44400);
                INSERT INTO doodad_func_groups VALUES(1,13223),(2,14672),(3,16304),(4,15145),(5,5389),(6,999);
                INSERT INTO doodad_funcs VALUES(1,'DoodadFuncUse',1,13986),(1,'DoodadFuncLootPack',1,0),
                    (2,'DoodadFuncUse',2,0),(3,'DoodadFuncUse',2,0),(3,'DoodadFuncLootItem',1,0),
                    (4,'DoodadFuncFakeUse',3,0),(4,'DoodadFuncLootPack',1,0),
                    (5,'DoodadFuncUse',2,0),(6,'DoodadFuncUse',2,0),(6,'DoodadFuncLootPack',1,0);
            """)
            db.commit(); db.close()
            (root / "names.json").write_text(json.dumps({}), encoding="utf-8")
            result = {r["Id"]: r for r in export(root / "game.sqlite3", root / "names.json")}
            self.assertEqual(set(result), {1671, 13223, 14672, 16304, 15145})
            self.assertEqual(result[13223]["Category"], "Mining")
            self.assertEqual(result[13223]["Kind"], "Quest")
            self.assertIn("prerequisites are not monitored", result[13223]["Note"])
            self.assertEqual(result[16304]["Kind"], "Special")
            self.assertEqual(result[15145]["Category"], "Plants")
            self.assertEqual(result[15145]["Kind"], "Special")
            self.assertEqual(result[1671]["Kind"], "Standard")


if __name__ == "__main__":
    unittest.main()
