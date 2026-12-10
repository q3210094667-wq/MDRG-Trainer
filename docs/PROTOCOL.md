# 桥接协议 / Bridge Protocol

修改器与游戏内插件之间的通信协议。中文为主，末尾附英文摘要。

Modify only if you are extending the trainer; the app itself never needs a manual socket.

## 传输

- 监听：`127.0.0.1:49517`，只接受本机回环连接，**同一时刻只服务一个客户端**（新连接会顶掉旧连接，旧连接被静默断开，前端会自动重连）。
- 编码：UTF-8，无 BOM。
- 帧格式：一行一个 JSON 对象，以 `\n` 结束。
- 单行上限 **1 MB**，超过直接断开连接（防异常客户端打满内存）。
- 读取数组 / 结构体时单次最多 **32 MB**，超出部分截断（`len` 会同步收缩，不会越界读）。
- `hex` 单次最多 **8 KB**。

## 请求与响应

```json
{"id": 1, "cmd": "read", "args": {"cls": "GameVariables", "obj": "2060029604416", "field": "money"}}
```

```json
{"id": 1, "ok": true, "data": 9929}
```

失败时：

```json
{"id": 1, "ok": false, "error": "field not found: money"}
```

`id` 由客户端自增，用于对账；`ok=false` 一律带 `error` 文案（中文，直接可以展示给用户）。

## 指针与存活判定

- 所有对象指针是**十进制字符串或数字**（超过 2^53 时请用字符串），由 `gv`、`snapshot`、`collection`、`find` 取得。
- 读：对象指针失效时 `read` 返回 `null` 而不是抛异常。
- 写：`write` 要求目标区间可写且对象头类指针仍是已知类，否则返回「对象指针已失效，请刷新后重试」，游戏不受影响。
- 读档、切场景、新游戏都会让指针整体换代，前端必须重新 `gv`。插件在 `BeforeUnload` 与 `.ctor` 前置钩子里清空缓存。

## 命令

### 环境与元数据

| 命令 | 参数 | 返回 | 说明 |
| --- | --- | --- | --- |
| `ping` | – | `{pong:true,...}` | 探活，前端每轮轮询的第一枪 |
| `env` | – | `{pid, ready, classes}` | 只返回纯 .NET 数据；不读 `UnityEngine.Application`（通信线程读它有崩溃风险） |
| `classes` | – | 数组 `{ns,name,full,image}` | 全量类表（本作约 15 172 条） |
| `fields` | `cls` | 字段名 / 偏移 / 类型 / 尺寸 | 按类取字段表 |
| `info` | `cls` | 类元信息 | 调试用 |
| `ptr` | `cls` | 类指针（数字） | 调试用 |
| `classof` | `obj` | 类名或 `"invalid"` | 校验对象头 |
| `lookup` | `ns`,`name`（或 `cls`） | 类指针 | 按命名空间 + 名称定位 |
| `images` | – | 程序集列表 | 调试用 |
| `searchfield` | `type`,`image` | 命中列表 | 按字段类型反查类 |
| `statics` | `image` | 静态引用表 | |
| `staticsvalues` | `cls` | 静态字段值 | 扫到已释放引用会跳过 |

### 读写

| 命令 | 参数 | 返回 | 说明 |
| --- | --- | --- | --- |
| `read` | `cls`,`obj`,`field` | 值 / `null` | 引用字段返回指针；结构体返回 `"<struct>"`；失效指针返回 `null` |
| `write` | `cls`,`obj`,`field`,`value`,`type?` | `{ok,value}` | `type` 缺省按字段类型；float/double 拒绝 NaN / 无穷大；按字段范围钳制 |
| `readaddr` | `addr`,`type?` | 值 | 先做可读性校验，不可读返回错误 |
| `writeaddr` | `addr`,`type`,`value` | `{ok,value}` | 支持 `i1/u1/i2/u2/i4/u4/i8/u8/f4/f8`，按真实宽度写入并先校验可写 |
| `hex` | `obj`,`off?`,`len?` | 十六进制文本 | 上限 8 KB |

### 对象图

| 命令 | 参数 | 返回 | 说明 |
| --- | --- | --- | --- |
| `gv` | – | `{ptr}` | 当前 `GameVariables` 实例；`ptr=0` 表示还没进存档 |
| `snapshot` | `cls`,`obj` | 平表 `{field: value}` | 引用字段给指针数字，结构体给 `"<struct>"`；先做 `IsLiveObject` 校验 |
| `collection` | `obj`（**集合对象本身的指针**） | `{kind, items}` | 支持 `List<T>` / 数组 / `Dictionary` / `HashSet`；`SortedDictionary` 返回「不支持展开」 |
| `find` | `cls`,`max?`,`depth?`,`nodes?` | 实例指针数组 | 从静态根遍历对象图，默认最多 80 000 节点、深度 6、8 个命中 |
| `findat` | `cls`,`root`,`max?`,`depth?`,`nodes?` | 同上 | 从指定根开始遍历 |

### 成就（只读）

| 命令 | 参数 | 返回 | 说明 |
| --- | --- | --- | --- |
| `achstate` | – | `{ready, count, ids}` | 从存档容器直读已解锁 id |
| `achwarn` | – | 文案 | 返回「不要调用游戏方法」的提示 |
| `achdiag` | – | 容器指针与数量 | 纯内存读取，不反调游戏 |

成就的实际解锁由修改器**直接改写存档文件**完成（见 README），不经过本协议。

## 已禁用的命令

这些命令存在但固定返回错误，保留只为让旧版前端得到明确原因：

| 命令 | 原因 |
| --- | --- |
| `invoke` | `il2cpp_runtime_invoke` 在通信线程调用必然 `AccessViolation` |
| `achset` / `saveall` | 反调 `SaveContainer` / `SaveSingleton` 会崩游戏 |
| `scan` / `scanv` | 全内存扫描在 `Marshal.Copy` 阶段撞 GC 释放页，`CLR 0x80131506` 直接终止进程（托管代码 catch 不住） |

## 客户端约定

- 一次请求一次响应，不做流水线；超时（默认 6 s，`find` 12 s）后前端丢弃该响应并重建连接。
- 写入一律走后台队列，不在 UI 线程阻塞。
- 插件断开时 `il2cpp_thread_detach`，重连重新 `attach`；`attach` 失败时返回「引擎线程挂接失败，请重启游戏」，此时前端不会假装已连接。

---

## English summary

- Transport: line-delimited JSON over TCP `127.0.0.1:49517`, one client at a time, 1 MB max line, 32 MB max per array read, 8 KB hex cap.
- Envelope: `{"id":n,"cmd":"...","args":{...}}` → `{"id":n,"ok":true,"data":...}` or `{"id":n,"ok":false,"error":"..."}`.
- Object pointers come from `gv` / `snapshot` / `collection` / `find`; they are invalidated by loading a save or changing scenes, so re-query `gv`.
- `read` returns `null` for stale pointers, `write` refuses them with an error instead of corrupting memory.
- `collection` takes the pointer of the collection object itself and returns `{kind, items}`.
- Disabled on purpose: `invoke`, `achset`, `saveall`, `scan`, `scanv` — each of them crashes the game inside this IL2CPP build.
- Achievements are not unlocked through this protocol; the trainer rewrites the save file after the game exits.