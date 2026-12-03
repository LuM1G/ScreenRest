# 发版流程

GitHub 那边是自动的，Gitee 那边要手动补一次。

## 1. 发 GitHub Release（自动）

```bash
git tag -a v1.3.0 -m "ScreenRest v1.3.0

- 改动一
- 改动二"
git push origin v1.3.0
```

推完 tag 后，`.github/workflows/release.yml` 会自动构建、生成 `checksums.txt`，并把两个文件挂到 GitHub Release。等一两分钟去 Releases 页面看就行。

## 2. 发 Gitee Release（手动）

Gitee 的仓库同步只搬 git 对象（commit / 分支 / tag），**Release 和附件不会跟着同步**，必须单独建。

1. 打开 https://gitee.com/LuM1G/ScreenRest/releases/new
2. **标签**：选刚才推上去的那个 tag（同步有延迟的话，先去仓库页面点一下「刷新同步」）
3. **标题**：填版本号，如 `v1.3.0`
4. **描述**：把 GitHub Release 的内容粘过来
5. **附件**：上传两个文件
   - `ScreenRest.exe` —— 从 GitHub Release 下载，**不要用本地 build 的**，两边必须是同一个文件，否则校验和对不上
   - `checksums.txt` —— 同上，从 GitHub Release 下载
6. 点「发布」

## 3. 核对

Gitee Release 发完后，核对一下校验和是否和 GitHub 一致：

```bash
sha256sum ScreenRest.exe
# 与 checksums.txt 里的值对比
```

## 注意

- Gitee 的 tag 同步可能比 GitHub 慢几分钟。如果新建 Release 时找不到 tag，先去 Gitee 仓库页面手动触发一次同步。
- 两个平台的 Release 描述保持一致，免得用户看到不同内容。
