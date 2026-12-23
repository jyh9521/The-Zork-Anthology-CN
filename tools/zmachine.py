"""Z-machine story 文件的只读解析：文本解码、对象表、词典、反汇编。"""
import struct

A0 = "abcdefghijklmnopqrstuvwxyz"
A1 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
A2 = " \n0123456789.,!?_#'\"/\\-:()"

# (操作码, 是否带 store, 是否带 branch, 名称)，目前只收录 v1–v3 用到的指令
OP2 = {1: "je", 2: "jl", 3: "jg", 4: "dec_chk", 5: "inc_chk", 6: "jin", 7: "test", 8: "or", 9: "and",
       10: "test_attr", 11: "set_attr", 12: "clear_attr", 13: "store", 14: "insert_obj", 15: "loadw",
       16: "loadb", 17: "get_prop", 18: "get_prop_addr", 19: "get_next_prop", 20: "add", 21: "sub",
       22: "mul", 23: "div", 24: "mod"}
OP1 = {0: "jz", 1: "get_sibling", 2: "get_child", 3: "get_parent", 4: "get_prop_len", 5: "inc", 6: "dec",
       7: "print_addr", 9: "remove_obj", 10: "print_obj", 11: "ret", 12: "jump", 13: "print_paddr",
       14: "load", 15: "not"}
OP0 = {0: "rtrue", 1: "rfalse", 2: "print", 3: "print_ret", 4: "nop", 5: "save", 6: "restore", 7: "restart",
       8: "ret_popped", 9: "pop", 10: "quit", 11: "new_line", 12: "show_status", 13: "verify"}
OPV = {0: "call", 1: "storew", 2: "storeb", 3: "put_prop", 4: "sread", 5: "print_char", 6: "print_num",
       7: "random", 8: "push", 9: "pull", 10: "split_window", 11: "set_window", 19: "output_stream",
       20: "input_stream", 21: "sound_effect"}
STORE = {"or", "and", "loadw", "loadb", "get_prop", "get_prop_addr", "get_next_prop", "add", "sub", "mul",
         "div", "mod", "get_sibling", "get_child", "get_parent", "get_prop_len", "load", "not", "call", "random"}
BRANCH = {"je", "jl", "jg", "dec_chk", "inc_chk", "jin", "test", "test_attr", "jz", "get_sibling", "get_child",
          "save", "restore", "verify"}
END = {"rtrue", "rfalse", "print_ret", "ret", "ret_popped", "jump", "quit"}


class Ins:
    __slots__ = ("addr", "name", "args", "store", "branch", "text", "next")


class Story:
    def __init__(self, data):
        self.d = data
        self.version = data[0]
        self.release = self.w(2)
        self.serial = data[18:24].decode("ascii")
        self.high, self.pc, self.dict, self.objects, self.globals, self.static = (self.w(i) for i in (4, 6, 8, 10, 12, 14))
        self.abbrev = self.w(24)
        self.length = self.w(26) * (2 if self.version <= 3 else 4 if self.version <= 5 else 8)
        self.checksum = self.w(28)

    def w(self, a):
        return struct.unpack_from(">H", self.d, a)[0]

    def s(self, a, depth=0):
        """解码 a 处的字符串，返回 (文本, 结束地址)。"""
        z = []
        while True:
            v = self.w(a)
            a += 2
            z += [v >> 10 & 31, v >> 5 & 31, v & 31]
            if v & 0x8000:
                break
        out, shift, i = [], 0, 0
        while i < len(z):
            c = z[i]
            i += 1
            if c == 0:
                out.append(" ")
            elif c in (1, 2, 3):
                if i < len(z) and depth == 0:
                    e = self.w(self.abbrev + 2 * (32 * (c - 1) + z[i])) * 2
                    out.append(self.s(e, 1)[0])
                i += 1
            elif c in (4, 5):
                shift = c - 3
                continue
            elif shift == 2 and c == 6:
                if i + 1 < len(z):
                    out.append(chr(z[i] << 5 | z[i + 1]))
                i += 2
            else:
                out.append((A0, A1, A2)[shift][c - 6])
            shift = 0
        return "".join(out), a

    def object_count(self):
        # 对象表紧跟着属性表，第一个属性表地址即对象表终点
        base = self.objects + 62
        first, n = 1 << 30, 0
        while base + 9 * n < first:
            first = min(first, self.w(base + 9 * n + 7))
            n += 1
        return n

    def obj(self, n):
        a = self.objects + 62 + 9 * (n - 1)
        parent, sibling, child, props = self.d[a + 4], self.d[a + 5], self.d[a + 6], self.w(a + 7)
        name = self.s(props + 1)[0] if self.d[props] else ""
        p = props + 1 + 2 * self.d[props]
        pd = {}
        while self.d[p]:
            size = (self.d[p] >> 5) + 1
            pd[self.d[p] & 31] = (p + 1, self.d[p + 1:p + 1 + size])
            p += 1 + size
        return dict(n=n, name=name, parent=parent, sibling=sibling, child=child, props=pd, addr=props)

    def words(self):
        a = self.dict
        a += 1 + self.d[a]
        size, n = self.d[a], self.w(a + 1)
        a += 3
        return {a + i * size: (self.s(a + i * size)[0].rstrip(), self.d[a + i * size + 4:a + (i + 1) * size]) for i in range(n)}

    def ins(self, a):
        r = Ins()
        r.addr, r.text, r.branch, r.store = a, None, None, None
        d = self.d
        op = d[a]
        a += 1
        types = []
        if op < 0x80:
            types = [2 if op & 64 else 1, 2 if op & 32 else 1]
            name = OP2.get(op & 31)
        elif op < 0xB0:
            types = [op >> 4 & 3]
            name = OP1.get(op & 15)
        elif op < 0xC0:
            name = OP0.get(op & 15)
        else:
            name = (OP2 if op < 0xE0 else OPV).get(op & 31)
            t = d[a]
            a += 1
            for sh in (6, 4, 2, 0):
                if t >> sh & 3 == 3:
                    break
                types.append(t >> sh & 3)
        if name is None:
            raise ValueError("bad opcode %02x at %05x" % (op, r.addr))
        r.name, r.args = name, []
        for t in types:
            if t == 0:
                r.args.append(("n", self.w(a)))
                a += 2
            else:
                r.args.append(("n" if t == 1 else "v", d[a]))
                a += 1
        if name in STORE:
            r.store = d[a]
            a += 1
        if name in BRANCH:
            b = d[a]
            a += 1
            off = b & 63
            if not b & 64:
                off = off << 8 | d[a]
                a += 1
                if off & 0x2000:
                    off -= 0x4000
            r.branch = (bool(b & 128), off if off in (0, 1) else a + off - 2)
        if name in ("print", "print_ret"):
            r.text, a = self.s(a)
        r.next = a
        return r

    def routine(self, a):
        """反汇编 a 处的例程，返回 (局部变量数, 指令列表, 结束地址)。"""
        n = self.d[a]
        if n > 15:
            raise ValueError("bad routine header at %05x" % a)
        p, far, out = a + 1 + 2 * n, 0, []
        while True:
            i = self.ins(p)
            out.append(i)
            p = i.next
            if i.branch and i.branch[1] > 1:
                far = max(far, i.branch[1])
            if i.name == "jump":
                v = i.args[0][1]
                far = max(far, p + (v - 65536 if v > 32767 else v) - 2)
            if i.name in END and p > far:
                return n, out, p

    def chain(self, a, n):
        """a 处起能否连续解析出 n 个例程。"""
        for _ in range(n):
            try:
                a = self.routine(a)[2]
            except (ValueError, IndexError, struct.error):
                return False
            a += a & 1
        return True

    def code(self):
        """从入口例程开始顺序扫描全部例程，返回 {地址: (局部变量数, 指令列表)} 与代码区终点。

        编译器会在 return 之后留下不可达的指令，遇到时向后找下一个能连续解析的偶数地址。
        """
        a, out = self.pc - 1, {}
        while a < self.length:
            try:
                n, ins, e = self.routine(a)
            except (ValueError, IndexError, struct.error):
                b = next((b for b in range(a + 2, min(a + 400, self.length), 2) if self.chain(b, 6)), None)
                if b is None:
                    break
                a = b
                continue
            out[a] = (n, ins)
            a = e + (e & 1)
        return out, a
