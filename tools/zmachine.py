"""Z-machine story 文件的只读解析：文本解码、对象表、词典、反汇编。"""
import struct

A0 = "abcdefghijklmnopqrstuvwxyz"
A1 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
A2 = " \n0123456789.,!?_#'\"/\\-:()"

# 各版本通用的操作码，V4、V5、V6 里另有不同的单独列出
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
OPE = {}
OP2_V4 = {25: "call_2s"}
OP1_V4 = {8: "call_1s"}
OPV_V4 = {12: "call_vs2", 13: "erase_window", 14: "erase_line", 15: "set_cursor", 16: "get_cursor", 17: "set_text_style",
          18: "buffer_mode", 22: "read_char", 23: "scan_table"}
OP2_V5 = {26: "call_2n", 27: "set_colour", 28: "throw"}
OP1_V5 = {15: "call_1n"}
OP0_V5 = {5: None, 6: None, 9: "catch", 15: "piracy"}
OPV_V5 = {4: "aread", 24: "not", 25: "call_vn", 26: "call_vn2", 27: "tokenise", 28: "encode_text", 29: "copy_table",
          30: "print_table", 31: "check_arg_count"}
OPE_V5 = {0: "save", 1: "restore", 2: "log_shift", 3: "art_shift", 4: "set_font", 9: "save_undo", 10: "restore_undo"}
OPE_V6 = {5: "draw_picture", 6: "picture_data", 7: "erase_picture", 8: "set_margins", 16: "move_window", 17: "window_size",
          18: "window_style", 19: "get_wind_prop", 20: "scroll_window", 21: "pop_stack", 22: "read_mouse", 23: "mouse_window",
          24: "push_stack", 25: "put_wind_prop", 26: "print_form", 27: "make_menu", 28: "picture_table"}
STORE = {"or", "and", "loadw", "loadb", "get_prop", "get_prop_addr", "get_next_prop", "add", "sub", "mul",
         "div", "mod", "get_sibling", "get_child", "get_parent", "get_prop_len", "load", "not", "call", "random",
         "call_1s", "call_2s", "call_vs2", "read_char", "scan_table", "aread", "catch", "log_shift", "art_shift", "set_font",
         "save_undo", "restore_undo", "get_wind_prop"}
BRANCH = {"je", "jl", "jg", "dec_chk", "inc_chk", "jin", "test", "test_attr", "jz", "get_sibling", "get_child",
          "save", "restore", "verify", "piracy", "scan_table", "check_arg_count", "picture_data", "push_stack", "make_menu"}
END = {"rtrue", "rfalse", "print_ret", "ret", "ret_popped", "jump", "quit", "throw"}
CALLS = {"call", "call_1s", "call_2s", "call_vs2", "call_1n", "call_2n", "call_vn", "call_vn2"}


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
        v = self.version
        self.op2, self.op1, self.op0, self.opv, self.ope = (dict(t) for t in (OP2, OP1, OP0, OPV, OPE))
        for n, extra in ((4, (OP2_V4, OP1_V4, {}, OPV_V4, {})), (5, (OP2_V5, OP1_V5, OP0_V5, OPV_V5, OPE_V5)), (6, ({}, {}, {}, {}, OPE_V6))):
            if v >= n:
                for t, e in zip((self.op2, self.op1, self.op0, self.opv, self.ope), extra):
                    t.update(e)
        self.store = STORE | ({"save", "restore"} if v >= 4 else set()) | ({"pull"} if v == 6 else set())
        self.branch = BRANCH - ({"save", "restore"} if v >= 4 else set())
        self.even = 2 if v <= 3 else 4   # 例程和高位字符串的对齐
        self.obj_base, self.obj_size = (62, 9) if v <= 3 else (126, 14)

    def routine_addr(self, p):
        """压缩的例程地址换成字节地址。"""
        return p * 2 if self.version <= 3 else p * 4 + (self.w(40) * 8 if self.version == 6 else 0)

    def string_addr(self, p):
        """压缩的字符串地址换成字节地址。"""
        return p * 2 if self.version <= 3 else p * 4 + (self.w(42) * 8 if self.version == 6 else 0)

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
        base, size = self.objects + self.obj_base, self.obj_size
        first, n = 1 << 30, 0
        while base + size * n < first:
            first = min(first, self.w(base + size * n + size - 2))
            n += 1
        return n

    def obj(self, n):
        a = self.objects + self.obj_base + self.obj_size * (n - 1)
        if self.version <= 3:
            parent, sibling, child, props = self.d[a + 4], self.d[a + 5], self.d[a + 6], self.w(a + 7)
        else:
            parent, sibling, child, props = (self.w(a + i) for i in (6, 8, 10, 12))
        name = self.s(props + 1)[0] if self.d[props] else ""
        p = props + 1 + 2 * self.d[props]
        pd = {}
        while self.d[p]:
            v, p = self.d[p], p + 1
            if self.version <= 3:
                number, size = v & 31, (v >> 5) + 1
            else:
                number, size = v & 63, 2 if v & 64 else 1
                if v & 128:
                    size, p = self.d[p] & 63 or 64, p + 1
            pd[number] = (p, self.d[p:p + size])
            p += size
        return dict(n=n, name=name, parent=parent, sibling=sibling, child=child, props=pd, addr=props)

    def words(self):
        a = self.dict
        a += 1 + self.d[a]
        size, n = self.d[a], self.w(a + 1)
        a += 3
        return {a + i * size: (self.s(a + i * size)[0].rstrip(), self.d[a + i * size + (4 if self.version <= 3 else 6):a + (i + 1) * size]) for i in range(n)}

    def ins(self, a):
        r = Ins()
        r.addr, r.text, r.branch, r.store = a, None, None, None
        d = self.d
        op = d[a]
        a += 1
        types = []
        if op == 0xBE and self.version >= 5:
            name = self.ope.get(d[a])
            a += 1
            count = 1
        elif op < 0x80:
            types = [2 if op & 64 else 1, 2 if op & 32 else 1]
            name, count = self.op2.get(op & 31), 0
        elif op < 0xB0:
            types = [op >> 4 & 3]
            name, count = self.op1.get(op & 15), 0
        elif op < 0xC0:
            name, count = self.op0.get(op & 15), 0
        else:
            name = (self.op2 if op < 0xE0 else self.opv).get(op & 31)
            count = 2 if name in ("call_vs2", "call_vn2") else 1
        codes = [d[a + i] >> sh & 3 for i in range(count) for sh in (6, 4, 2, 0)]
        a += count
        types += codes[:codes.index(3)] if 3 in codes else codes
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
        if name in self.store:
            r.store = d[a]
            a += 1
        if name in self.branch:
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
        p, far, out = a + 1 + (2 * n if self.version <= 4 else 0), 0, []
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
            a += -a % self.even
        return True

    def code(self):
        """从入口例程开始顺序扫描全部例程，返回 {地址: (局部变量数, 指令列表)} 与代码区终点。

        编译器会在 return 之后留下不可达的指令，遇到时向后找下一个能连续解析的偶数地址。
        """
        a = self.pc - 1 if self.version != 6 else self.routine_addr(self.pc)
        if self.version > 3:
            a = self.first_routine(a)
        out, end = self.scan(a)
        while self.version > 3:
            # 入口之前的例程没有扫到时，从最低的调用目标重新开始
            t = [self.routine_addr(i.args[0][1]) for _, r in out.values() for i in r if i.name in CALLS and i.args[0][0] == "n" and i.args[0][1]]
            low = min(t)
            if low >= a:
                break
            a = low
            out, end = self.scan(a)
        return out, end

    def scan(self, a):
        out = {}
        while a < self.length:
            try:
                n, ins, e = self.routine(a)
            except (ValueError, IndexError, struct.error):
                b = next((b for b in range(a + self.even, min(a + 400, self.length), self.even) if self.chain(b, 6)), None)
                if b is None:
                    break
                a = b
                continue
            out[a] = (n, ins)
            a = e + -e % self.even
        return out, a

    def first_routine(self, a):
        """入口例程不在代码区开头时，向前找能一直连续解析到入口的最低地址。"""
        known, b = {a}, a - self.even
        while b >= self.static and b > a - 60000:
            try:
                e = self.routine(b)[2]
                if e + -e % self.even in known:
                    known.add(b)
            except (ValueError, IndexError, struct.error):
                pass
            b -= self.even
        return min(known)
