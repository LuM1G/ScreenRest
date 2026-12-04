# 发版流程

GitHub 自动，Gitee 手动补一次（两种方式，API 更快）。

## 0. 发版前检查

```bash
# 版本号要和 tag 一致
grep AssemblyFileVersion ScreenRest.cs

# 确认能干净构建
rm -f ScreenRest.exe && cmd //c build.cmd && ls -l ScreenRest.exe
```

版本号在 `ScreenRest.cs` 顶部，改这两行：

```csharp
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]
```

顺手看一眼 exe 体积。图标或资源变动会让它明显变大，README 里的体积说明要同步改。

## 1. 推代码到两边

```bash
git push origin main
git push gitee main
```

## 2. 发 GitHub Release（自动）

```bash
git tag -a v1.3.0 -m "ScreenRest v1.3.0

- 改动一
- 改动二"
git push origin v1.3.0
```

Actions 会自动构建、生成 `checksums.txt`、挂到 Release。约一两分钟。

## 3. 发 Gitee Release

Gitee 的仓库同步只搬 git 对象（commit / 分支 / tag），**Release 和附件不会跟着同步**，必须单独建。

先把 tag 推过去：

```bash
git push gitee v1.3.0
```

然后二选一。

### 方式 A：API（快，推荐）

需要 Gitee 私人令牌（https://gitee.com/profile/personal_access_tokens，勾 `projects`）。**用完立刻删掉令牌。**

```bash
TOKEN=你的令牌
TAG=v1.3.0

# 从 GitHub Release 下载产物，保证两边同一个文件
mkdir -p /tmp/rel && cd /tmp/rel
gh release download $TAG --repo LuM1G/ScreenRest

# 建 Release
curl -s -X POST "https://gitee.com/api/v5/repos/LuM1G/ScreenRest/releases" \
  -H "Content-Type: application/json" \
  -d "{\"access_token\":\"$TOKEN\",\"tag_name\":\"$TAG\",\"name\":\"$TAG\",\"body\":\"发版说明\",\"target_commitish\":\"main\"}"

# 上传附件（把 <id> 换成上一步返回的 id）
curl -s -X POST "https://gitee.com/api/v5/repos/LuM1G/ScreenRest/releases/<id>/attach_files" \
  -F "access_token=$TOKEN" -F "file=@ScreenRest.exe"
curl -s -X POST "https://gitee.com/api/v5/repos/LuM1G/ScreenRest/releases/<id>/attach_files" \
  -F "access_token=$TOKEN" -F "file=@checksums.txt"
```

### 方式 B：网页

1. 打开 https://gitee.com/LuM1G/ScreenRest/releases/new
2. 标签选刚推的 tag，标题填版本号，描述从 GitHub 粘过来
3. 附件上传 `ScreenRest.exe` 和 `checksums.txt`——**必须从 GitHub Release 下载**，不要用本地 build 的
4. 发布

## 4. 核对

三方哈希必须一致（Gitee 上的文件 / GitHub 上的文件 / checksums.txt 里声明的值）：

```bash
grep -oE '[a-f0-9]{64}' checksums.txt
```

## 注意

- 本地 `build.cmd` 和 CI 构建的哈希**不会相同**（`csc.exe` 会嵌入时间戳），这正常。要核对的是发布产物之间的一致性，不是本地和 CI 之间。
- Gitee 的 tag 同步可能比 GitHub 慢。用 API 时如果报 tag 不存在，先 `git push gitee <tag>`。
- 两个平台的 Release 描述保持一致，免得用户看到不同内容。
