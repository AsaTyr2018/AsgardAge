"""Asset-free tests execute the compiled replacement in an actual Lua 5.1 VM."""
from pathlib import Path
import unittest
from lupa.lua51 import LuaRuntime

MOCK=b'''
ended=0; calls={}; fail=false; language="en_us"
local function widget(id)
 local w={id=id,handlers={},children={},width=1920,height=1200}
 function w:CreateChildWidget(kind,id) local c=widget(id);self.children[id]=c;return c end
 function w:CreateWidget(kind,id) return self:CreateChildWidget(kind,id) end
 function w:EnablePick(value) self.pick=value end
 function w:AddAnchor(...) end
 function w:RemoveAllAnchors() end
 function w:SetExtent(x,y) self.width=x;self.height=y end
 function w:GetWidth() return self.width end
 function w:GetHeight() return self.height end
 function w:CreateColorDrawableByKey(...) return widget("black") end
 function w:CreateImageDrawable(...) return widget("fallback") end
 function w:Show(value) self.visible=value end
 function w:SetStyle(...) end
 function w:SetText(value) self.text=value end
 function w:EnableFocus(...) end
 function w:SetFocus() self.focused=true end
 function w:SetHandler(name,fn) self.handlers[name]=fn end
 function w:ReleaseHandler(name) self.handlers[name]=nil end
 function w:SetAviName(name)
  if fail and string.find(name,"asgardage_intro",1,true) then error("decoder unavailable") end
  table.insert(calls,name)
 end
 return w
end
UIParent=widget("root")
LOGIN_STAGE_TEXTURE_PATH={GAME_GRADE_BG="fallback.dds"}
X2Locale={GetLocale=function() return language end}
X2LoginCharacter={EndCurrentLoginStage=function() ended=ended+1 end}
'''

class IntroTests(unittest.TestCase):
    def setUp(self):
        self.lua=LuaRuntime(encoding=None,unpack_returned_tuples=True);self.lua.execute(MOCK)
        source=Path(__file__).with_name('native_intro.lua').read_bytes()
        fn=self.lua.execute(source);dump=self.lua.eval(b'string.dump')(fn)
        self.fn=self.lua.eval(b'function(s) return assert(loadstring(s)) end')(dump)
    def create(self,de=False):
        if de:self.lua.globals()[b'language']=b'de'
        self.w=self.fn(b'rating',b'UIParent');self.avi=self.w[b'children'][b'asgardageIntro'];self.skip=self.w[b'children'][b'skipIntro'];return self.w
    def show(self):self.w[b'handlers'][b'OnShow'](self.w)
    def test_duration_and_single_transition(self):
        self.create();self.show();self.w[b'OnUpdate'](self.w,60208);self.assertEqual(self.lua.globals()[b'ended'],0)
        self.w[b'OnUpdate'](self.w,1);self.w[b'OnUpdate'](self.w,1000);self.assertEqual(self.lua.globals()[b'ended'],1);self.assertFalse(self.avi[b'visible'])
        self.assertIn(b'black.avi',self.lua.globals()[b'calls'][2]);self.assertIsNone(self.w[b'handlers'][b'OnUpdate'])
    def test_skip_button_stops_sound_before_advancing(self):
        self.create();self.show();self.skip[b'handlers'][b'OnClick']();self.assertEqual(self.lua.globals()[b'ended'],1);self.assertIn(b'black.avi',self.lua.globals()[b'calls'][2])
    def test_escape(self):
        self.create();self.show();self.skip[b'handlers'][b'OnKeyUp'](self.skip,b'ESCAPE');self.assertEqual(self.lua.globals()[b'ended'],1)
    def test_hide_does_not_advance(self):
        self.create();self.show();self.w[b'OnHide'](self.w);self.assertEqual(self.lua.globals()[b'ended'],0);self.assertFalse(self.avi[b'visible']);self.assertIsNone(self.w[b'handlers'][b'OnUpdate'])
    def test_failed_setup_keeps_four_second_fallback(self):
        self.create();self.lua.globals()[b'fail']=True;self.show();self.assertFalse(self.avi[b'visible']);self.w[b'OnUpdate'](self.w,4000);self.assertEqual(self.lua.globals()[b'ended'],1)
    def test_aspect_and_resize(self):
        self.create();self.show();self.assertEqual((self.avi[b'width'],self.avi[b'height']),(1920,1080))
        self.w[b'width']=1000;self.w[b'height']=1000;self.w[b'OnScale'](self.w);self.assertEqual((self.avi[b'width'],self.avi[b'height']),(1000,562))
    def test_repeat_show_resets_elapsed(self):
        self.create();self.show();self.w[b'OnUpdate'](self.w,20000);self.w[b'OnHide'](self.w);self.show();self.w[b'OnUpdate'](self.w,50000);self.assertEqual(self.lua.globals()[b'ended'],0)
    def test_german_caption(self):
        self.create(de=True);self.assertEqual(self.skip[b'text'],'Intro überspringen'.encode())
    def test_english_caption(self):
        self.create();self.assertEqual(self.skip[b'text'],b'Skip intro')
    def test_unrelated_key_does_not_skip(self):
        self.create();self.show();self.skip[b'handlers'][b'OnKeyUp'](self.skip,b'A');self.assertEqual(self.lua.globals()[b'ended'],0)

if __name__=='__main__':unittest.main()
