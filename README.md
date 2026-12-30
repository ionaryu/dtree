# DriveTree

<img src="docs/DriveTree-icon.png" width="96" alt="DriveTree 아이콘">

**C: 드라이브의 남은 공간이 어디로 갔는지 찾아주는 Windows용 디스크 공간 분석 프로그램입니다.**

- 최신 .NET 11(`net11.0-windows`) WinForms로 만든 네이티브 Windows GUI
- 외부 NuGet 패키지 없음
- 왼쪽: 폴더·파일 크기 목록과 비중 막대 / 오른쪽: 트리맵과 선택 항목 상세 정보
- 관리자 권한이면 NTFS 파일 목록(MFT)을 직접 읽는 빠른 검사, 아니면 폴더 탐색
- 접근 거부·제외 항목을 숨기지 않고 결과 화면에 표시
- 읽기 전용 분석 도구입니다. 파일을 지우거나 정리하지 않습니다.

이 프로젝트는 `E:\rclonetray`의 로컬 설정(패키지 없는 WinForms 단일 실행 구조, PerMonitorV2 고해상도 지원, `asInvoker` 매니페스트와 명시적 관리자 재시작)을 참고해 .NET 11과 DriveTree만의 화면·검사 엔진으로 새로 만들었습니다.

## 바로 실행

| 파일 | 설명 |
| --- | --- |
| [`dist/DriveTree-1.0.0-win-x64-portable.exe`](dist/DriveTree-1.0.0-win-x64-portable.exe) | **권장.** .NET 런타임을 따로 설치하지 않아도 되는 x64 단일 실행 파일 (약 50 MB) |
| [`dist/DriveTree-1.0.0-win-x64-portable.exe.sha256`](dist/DriveTree-1.0.0-win-x64-portable.exe.sha256) | 실행 파일의 SHA-256 |
| [`artifacts/publish/framework-dependent/DriveTree.exe`](artifacts/publish/framework-dependent/DriveTree.exe) | .NET 11 Desktop 런타임이 설치된 PC용 작은 실행 파일 |

Windows 10/11 x64에서 실행합니다. 처음 열면 `C:`가 선택된 시작 화면이 나오고, **검사 시작**을 누르면 검사가 시작됩니다.

## 사용법

### 기본 흐름

1. 위쪽 도구막대에서 드라이브를 고르거나 **폴더 선택**으로 특정 폴더를 고릅니다.
2. **검사 시작**을 누릅니다. 진행 화면에서 찾은 크기, 파일 수, 경과 시간, 현재 경로를 보여 줍니다.
3. 검사가 끝나면 왼쪽 목록에서 큰 항목부터 보여 줍니다.
   - 폴더 행을 두 번 클릭하거나 `Enter`를 누르면 그 폴더로 들어갑니다.
   - 파일 행을 두 번 클릭하면 탐색기에서 파일 위치를 엽니다.
   - `Backspace` 또는 위쪽 경로( breadcrumb )를 누르면 상위 폴더로 이동합니다.
   - 오른쪽 트리맵 타일을 클릭하면 같은 항목이 목록에서 선택되고, 두 번 클릭하면 폴더로 들어가거나 파일 위치를 엽니다.
4. 목록 오른쪽 위의 **기준: 디스크 사용 ▾**을 누르면 정렬·비중 기준을 **파일 크기**와 **디스크 사용** 사이에서 바꿉니다.
5. **보고서 저장**으로 현재 결과를 JSON(전체 트리와 파일 포함) 또는 CSV(폴더 목록)로 저장합니다.

### 그 밖의 기능

- **검사 대상 바꾸기**: 드라이브 선택 상자 또는 **폴더 선택**. 검사 중에는 바꿀 수 없습니다.
- **취소**: 검사 중 도구막대의 **취소**. 이전 결과가 있으면 그 결과를 그대로 유지합니다.
- **관리자 권한으로 재시작**: 표준 권한으로 드라이브 전체를 검사한 뒤 더 정확하고 빠르게 다시 보려면 누릅니다. Windows UAC 확인 창이 뜨고, 승인하면 관리자 권한 새 창에서 같은 대상을 자동으로 검사합니다.
- **검사 내역 보기**: 결과 위의 노란 안내 띠 오른쪽 단추. 접근 거부·읽기 실패 폴더 목록과 제외 크기, 검사 합계와 볼륨 사용량의 차이를 보여 줍니다.
- **오른쪽 단추 메뉴**: 탐색기에서 열기, 폴더로 들어가기, 경로 복사, 현재 폴더 열기, 상위 폴더로 이동.
- **키보드**: 목록에서 위/아래/PageUp/PageDown/Home/End로 이동, `Enter`로 열기, `Backspace`로 상위 폴더. 시작 화면에서는 `Enter` 또는 `Space`로 검사를 시작합니다.

## 검사 방식과 정확도

### 1. NTFS 빠른 검사 (관리자 권한 + NTFS 드라이브 전체)

- 관리자 권한으로 NTFS 볼륨의 `$MFT`를 직접 읽습니다. 레코드 0에서 데이터 구간을 구해 파일 목록 전체를 순서대로 읽고, 각 파일의 부모 폴더 참조로 트리를 다시 만듭니다.
- 파일 이름과 크기, 실제 할당 크기, 하드 링크, 확장 레코드에 있는 데이터 크기, 재분석 지점을 처리합니다.
- 압축·스파스 파일은 NTFS가 기록한 실제 할당 크기를 사용합니다.
- NTFS 메타파일(`$MFT`, `$LogFile`, `$Bitmap` 등)과 폴더 인덱스 영역은 파일 크기 합계에 넣지 않고 별도 제외 크기로 셉니다.
- 검사 합계가 볼륨 사용량과 15% 넘게 다르면 잘못된 결과를 보여 주지 않고 **폴더 탐색으로 자동 대체**하며, 결과 화면에 그 이유를 표시합니다.

### 2. 폴더 탐색 (표준 권한 또는 폴더·비NTFS 대상)

- Windows `GetFileInformationByHandleEx(FILE_ID_BOTH_DIR_INFO)`로 폴더를 병렬 탐색합니다(기본 최대 8개 작업).
- Windows가 돌려주는 실제 할당 크기와 NTFS 파일 ID를 사용하므로, 하드 링크는 트리 전체에서 한 번만 셉니다.
- 정션·심볼릭 링크는 폴더 목록에 표시하되 내부를 따라 들어가지 않습니다. 같은 내용을 두 번 세거나 순환하지 않게 하기 위해서입니다.
- 접근 거부 폴더는 건너뛰고 개수와 경로를 기록합니다. 검사 결과가 일부만 포함되었으면 안내 띠와 상태 표시줄에 **일부 폴더 제외**로 표시합니다.

### 두 방식에서 꼭 알아 둘 점

- **파일 크기**는 파일의 논리적 길이, **디스크 사용**은 실제로 차지한 할당 크기입니다. 기본 정렬과 비중은 **디스크 사용** 기준입니다.
- 표시 크기는 검사 중에도 바뀌는 파일 때문에 Windows 탐색기나 드라이브 속성의 사용량과 조금 다를 수 있습니다. 차이가 크면 안내 띠와 **검사 내역 보기**에서 이유를 확인하세요.
- NTFS 메타데이터, 폴더 인덱스, 대체 데이터 스트림(ADS), 아주 희귀한 확장 레코드 전용 메타데이터는 합계에 일부 또는 전부 빠질 수 있습니다.
- 하드 링크로 이어진 파일은 목록에 각 위치가 보일 수 있지만, 합계에는 한 번만 들어갑니다. 합계에 들어가지 않은 위치는 흐리게 표시되고 상세 카드에 **하드 링크** 배지가 붙습니다.
- 관리자 권한으로 검사해도 일부 시스템 폴더는 접근 거부로 남을 수 있습니다. 그 경우도 숨기지 않고 표시합니다.
- 파일을 지우거나 이동하지 않습니다. 탐색기 열기와 경로 복사만 합니다.

## 명령줄 사용

창 없이 검사 결과를 JSON으로 저장할 수 있습니다. 자동화나 정기 점검에 쓸 수 있습니다.

```powershell
# 폴더 검사 (현재 권한에 맞는 방식 자동 선택)
.\dist\DriveTree-1.0.0-win-x64-portable.exe --scan "C:\Users\me\AppData\Local\Packages" --export ".\packages.json"

# 검사 방식을 지정
.\dist\DriveTree-1.0.0-win-x64-portable.exe --scan "D:\" --export ".\drive-d.json" --engine directory
```

- `--scan <폴더> --export <JSON 파일>`: 창을 열지 않고 검사한 뒤 JSON을 씁니다. 성공 `0`, 실패 `1`.
- `--engine auto|directory|mft`: 검사 방식 선택(기본 `auto`).
- 실패하면 같은 이름에 `.error.txt`를 붙인 파일에 오류 내용을 쓰고 `%LOCALAPPDATA%\DriveTree\DriveTree.log`에도 기록합니다.
- 실패하거나 끝났을 때 PowerShell에서 기다리려면 `Start-Process -Wait -PassThru`를 쓰세요. GUI 하위 시스템 실행 파일이라 일반 호출은 바로 다음 줄로 넘어갈 수 있습니다.

GUI 실행 시 쓸 수 있는 인수:

- `--scan-root <폴더>`: 창을 연 뒤 그 폴더 검사를 바로 시작합니다. 관리자 재시작과 시작 화면의 **검사 시작**이 이 인수를 씁니다.
- `--engine auto|directory|mft`: 검사 방식을 고정합니다.

### JSON 구조

- 루트: `tool`, `formatVersion`, `generatedAt`, `rootPath`, `engine`, `engineName`, `durationSeconds`, `volume`, `summary`, `issues`, `tree`
- `summary`: `allocatedBytes`, `logicalBytes`, `files`, `folders`, `usedBytes`, `totalBytes`, `freeBytes`, `coverageOfUsed`, `accessDeniedDirectories`, `unreadableDirectories`, `reparseDirectories`, `reparseFiles`, `hardLinkAliases`, `orphanFiles`, `excludedFiles`, `excludedBytes`, `invalidRecords`, `isPartial`, `fallbackReason`
- `tree`의 각 노드: `name`, `path`, `allocatedBytes`, `logicalBytes`, `fileCount`, `folderCount`, `folders`(하위 폴더 배열), `files`(바로 아래 파일 배열)
- 파일 항목: `name`, `allocatedBytes`, `logicalBytes`, 필요하면 `hardLinkAlias`, `reparsePoint`

CSV는 폴더 한 줄씩 `Path,AllocatedBytes,LogicalBytes,CountedFiles,Subfolders,Synthetic,ReparsePoint` 열로 저장합니다. Excel에서 한글이 깨지지 않도록 UTF-8 BOM을 붙입니다.

## 소스에서 빌드

준비물: .NET 11 SDK와 Windows Desktop 대상 팩(이 PC에 설치되어 있음), PowerShell 7.

```powershell
# 테스트만 실행 (외부 테스트 프레임워크 없이 콘솔 실행)
dotnet run --project .\tests\DriveTree.Tests\DriveTree.Tests.csproj -c Release

# 테스트 → 프레임워크 종속 게시 → 자체 포함 단일 exe 게시 → SHA-256 생성
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

- `scripts\build-release.ps1`은 먼저 `artifacts\publish`와 `dist`만 지우고 다시 만듭니다.
- 결과:
  - `artifacts\publish\framework-dependent\DriveTree.exe` (+ `.dll`, `.json`)
  - `artifacts\publish\self-contained\DriveTree.exe`
  - `dist\DriveTree-1.0.0-win-x64-portable.exe`와 `.sha256`
- 테스트를 건너뛰려면 `-SkipTests`를 붙입니다.
- 아이콘을 다시 만들려면 `python .\scripts\generate-icon.py` (Pillow 필요).

## 폴더 구조

```text
DriveTree.sln
src/
  DriveTree.Core/               검사 엔진과 분석 (UI 의존 없음)
    Models/                     DirNode, FileItem, EntryView, ScanResult 등
    Scanning/                   MftParser, MftTreeAssembler, MftScanner,
                                DirectoryScanner, ScanService, NTFS/폴더 네이티브 호출
    Analysis/                   TreemapLayout, ReportExporter
    Util/                       ByteSize, PathUtil, Elevation
  DriveTree/                    WinForms GUI (net11.0-windows)
    Program.cs                  시작점, 명령줄, 헤드리스 모드
    UI/MainForm.cs              화면 구성, 검사 흐름, 탐색기·보고서 연동
    UI/Controls/                FolderExplorer, TreemapView, VolumeCard,
                                LandingView, ScanningView, ScanToolbar, SelectionCard 등
    UI/IssuesDialog.cs          제외 항목과 검사 요약 창
    Services/                   설정, 탐색기 열기, 관리자 재시작, DWM, 로그
    Assets/DriveTree.ico
tests/
  DriveTree.Tests/              테스트 러너와 28개 테스트
scripts/
  generate-icon.py
  build-release.ps1
docs/DriveTree-icon.png
dist/                           최종 실행 파일과 체크섬
```

## 확인한 내용과 현재 한계

이 작업 환경에서 확인한 것:

- Release 구성에서 자동 테스트 28개 통과.
  - 파일 크기 표시, 폴더 합계·정렬·비중, 경로 처리, 트리맵 배치(겹침·면적·가중치)
  - 합성 NTFS FILE 레코드의 fixup, 파일 이름·부모 참조, 상주/비상주 데이터, 압축 할당 크기, 확장 레코드, data run(음수 델타·스파스·잘린 입력)
  - MFT 트리 조립: 폴더 연결, 하드 링크 한 번 세기, DOS 짧은 이름 제거, 부모 참조 불일치·고아 파일, 정션 아래 제외, 메타파일 제외, 손상 레코드 처리
  - 실제 임시 폴더 검사: 하드 링크 중복 제거, 정션 미탐색, 긴 경로, 빈 폴더, 취소 토큰
  - JSON/CSV 내보내기와 CSV 인용 처리, MFT 적합성 검사
- 실제 `C:` 드라이브를 표준 권한으로 GUI에서 검사: 파일 1,830,648개, 폴더 약 916,000개, 검사 크기 643.4 GB, 접근 거부 폴더 553개, 16.9초(다른 실행에서는 24.5초). 접근 거부 항목이 안내 띠와 상세 창에 표시됨.
- 실제 `C:\Users\ionar\AppData\Local\Packages` 검사와 PowerShell 독립 확인이 일치함: 전체 101.1 GB, `CanonicalGroupLimited.Ubuntu_79rhkp1fndgsc` 95.78 GB(`LocalState\ext4.vhdx`).
- 실제 `E:\rclonetray\src`의 독립 확인(파일 91개, 논리 크기 3,461,731바이트)과 검사 결과가 일치함.
- 게시한 자체 포함 단일 실행 파일을 헤드리스 모드로 실행해 JSON 생성과 결과 일치를 확인함.

확인하지 못한 것과 한계:

- **관리자 권한 실제 NTFS 빠른 검사는 이 세션에서 직접 실행하지 못했습니다.** UAC 보안 확인 창을 자동으로 승인할 수 없었기 때문입니다. MFT 파서·트리 조립·적합성 검사는 합성 레코드와 단위 테스트로 검증했고, 실제 관리자 환경에서 실패하거나 사용량과 크게 다르면 자동으로 폴더 탐색으로 넘어갑니다. 관리자 권한으로 C:를 한 번 검사해 보고 결과가 이상하면 알려 주세요.
- 실제 압축·스파스 파일이 많은 볼륨에서 MFT 검사와 탐색기 사용량을 전수 대조하지는 못했습니다.
- 네트워크 드라이브, BitLocker 잠금 볼륨, FAT/exFAT의 NTFS 빠른 검사는 지원하지 않습니다(폴더 탐색은 가능).
- 화면 문구는 한국어만 있습니다.
- 파일 삭제·정리 기능은 일부러 넣지 않았습니다.

## 개인정보와 파일 위치

- 검사는 이 PC 안에서만 합니다. 네트워크로 아무것도 보내지 않습니다.
- 설정 파일: `%LOCALAPPDATA%\DriveTree\settings.json` (마지막 대상, 창 위치·크기, 최대화 여부)
- 로그: `%LOCALAPPDATA%\DriveTree\DriveTree.log`
- 저장한 JSON/CSV 보고서에는 전체 경로와 파일 이름이 들어갑니다. 다른 사람과 공유할 때는 내용을 확인하세요.

## 라이선스

[![License: MITNC-1.1](https://img.shields.io/badge/License-MITNC--1.1-red.svg)](https://github.com/the-shop/mitnc/blob/v1.1/LICENSE)

이 프로젝트는 **MIT + No Capture License (MITNC-1.1)** 로 배포합니다. 전문은 [LICENSE](LICENSE)에 있습니다.

MITNC-1.1은 MIT식 사용·수정·재배포·판매 권한을 주되, 공개 지식으로 학습한 AI 모델을 비대칭적으로 제한하거나 VIP에게만 제공하는 기관(Excluded Party)이 이 작업물을 사용·학습·복제하는 것을 허용하지 않는 소스 공개(source-available) 라이선스입니다. OSI 오픈 소스 인증 라이선스는 아닙니다.
