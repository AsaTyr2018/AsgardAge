"""Read-only structural validation of the client's 64-bit Lua 5.1 chunks.

Supports the client's additional int64 constant tag 254. It never executes assets.
"""
from dataclasses import dataclass
import struct

@dataclass
class Prototype:
    start:int
    end:int
    upvalues:int
    parameters:int
    max_stack:int
    code:list
    constants:list
    children:list

class Chunk:
    def __init__(self,data):
        self.data=data;self.pos=12;self.string_spans=[]
        if data[:11]!=bytes.fromhex('1b4c756151000104080408') or data[11] not in (0,8):
            raise ValueError('Unsupported Lua chunk layout')
        self.root=self.prototype()
        if self.pos!=len(data):raise ValueError('Trailing or truncated Lua chunk')
    def read(self,fmt):
        value=struct.unpack_from('<'+fmt,self.data,self.pos)[0];self.pos+=struct.calcsize('<'+fmt);return value
    def string(self):
        size=self.read('Q')
        if not size:return None
        if size>len(self.data)-self.pos:raise ValueError('Invalid Lua string size')
        value=self.data[self.pos:self.pos+size-1];self.pos+=size;return value
    def count(self):
        count=self.read('i')
        if count<0 or count>len(self.data):raise ValueError('Invalid Lua collection size')
        return count
    def prototype(self):
        start=self.pos;self.string();self.read('i');self.read('i')
        upvalues=self.read('B');parameters=self.read('B');self.read('B');stack=self.read('B')
        code=[self.read('I') for _ in range(self.count())];constants=[]
        for _ in range(self.count()):
            tag=self.read('B')
            if tag==0:value=None
            elif tag==1:value=bool(self.read('B'))
            elif tag==3:value=self.read('d')
            elif tag==254:value=self.read('q')
            elif tag==4:
                position=self.pos;value=self.string();self.string_spans.append((position,self.pos,value))
            else:raise ValueError('Unknown Lua constant tag: '+str(tag))
            constants.append(value)
        children=[self.prototype() for _ in range(self.count())]
        for _ in range(self.count()):self.read('i')
        for _ in range(self.count()):self.string();self.read('i');self.read('i')
        for _ in range(self.count()):self.string()
        return Prototype(start,self.pos,upvalues,parameters,stack,code,constants,children)

def at(root,path):
    for index in path:root=root.children[index]
    return root
