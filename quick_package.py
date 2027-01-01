import shutil
import subprocess
import sys
from pathlib import Path
from typing import TextIO

ROOT_PATH: Path = Path(__file__).resolve().parent

# 各种文件路径
file_sln: Path = ROOT_PATH / "Dopamine.sln"

# 文件夹路径
bin_packager: Path = ROOT_PATH / "Dopamine.Packager/bin/Release"
bin_main: Path = ROOT_PATH / "Dopamine/bin/Release"

# 可执行文件路径
packager_exe: Path = bin_main / "Dopamine.Packager.exe"
# MSBuild_exe: Path = Path("D:/Program Files/Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin/MSBuild.exe")
MSBuild_exe: Path = Path(
    "C:/Program Files/Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin/MSBuild.exe"
)


def build_m3u_manager():
    """调用 M3U Manager 的 build.py 脚本"""
    file_buildlog = ROOT_PATH / "m3u_build_output.log"
    m3u_build_script = ROOT_PATH / "M3U_Manager/build.py"
    if not m3u_build_script.exists():
        styled_print(f"Can't find {m3u_build_script}", styles=[Style.RED])
        sys.exit(5)

    print("Running M3U Manager build script ... ", end="", flush=True)
    try:
        with open(file_buildlog, "w") as log:
            subprocess.run(
                ["python", str(m3u_build_script)],
                check=True,
                stdout=log,
                stderr=subprocess.STDOUT,
            )
        styled_print("OK", styles=[Style.GREEN])
    except subprocess.CalledProcessError as e:
        styled_print(f"\nFailed running M3U build: {e}", styles=[Style.RED])
        sys.exit(5)


def compile_project() -> None:
    """调用 MSBuild 进行编译"""
    file_buildlog = ROOT_PATH / "build_output.log"
    print("Compiling ... ", end="", flush=True)
    try:
        with open(file_buildlog, "w") as log:
            subprocess.run(
                [
                    str(MSBuild_exe),
                    str(file_sln),
                    "/restore",
                    "/p:Configuration=Release",
                    "/p:Platform=Any CPU",
                    "/p:EnableProjectDataOnBuild=false",
                ],
                stdout=log,
                stderr=subprocess.STDOUT,
                check=True,
            )
        styled_print("OK", styles=[Style.GREEN])
    except subprocess.CalledProcessError as e:
        styled_print(f"\nFailed: {e}\nSee log: {file_buildlog}", styles=[Style.RED])
        sys.exit(2)


def copy_files(src: Path, dst: Path) -> None:
    """将 folder1 中的文件复制到 folder2"""
    try:
        print("Copying ... ", end="", flush=True)
        if src.is_dir():
            shutil.copytree(src, dst, dirs_exist_ok=True)

        elif src.is_file():
            dst_parent = dst.parent
            dst_parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src, dst)
        else:
            styled_print(f"\nSource {src} does not exist.", styles=[Style.RED])
            sys.exit(3)

        styled_print("OK", styles=[Style.GREEN])
    except Exception as e:
        styled_print(f"\nFailed: {e}", styles=[Style.RED])
        sys.exit(3)


def run_packager() -> None:
    """在新终端中执行 Packager.exe，由用户完成打包交互"""
    print("Runing Packager.exe ... ", end="", flush=True)
    if not packager_exe.exists():
        styled_print("\nFailed: can't find Packager.exe", styles=[Style.RED])
        sys.exit(4)

    styled_print("\nManipulate in a new window", styles=[Style.YELLOW])
    try:
        subprocess.Popen(f'start cmd /k "{packager_exe!s}"', cwd=bin_main, shell=True)

    except subprocess.CalledProcessError as e:
        styled_print(f"\nFailed: {e}", styles=[Style.RED])
        sys.exit(4)


class Style:
    BLACK = "\033[30m"
    RED = "\033[31m"
    GREEN = "\033[32m"
    YELLOW = "\033[33m"
    BLUE = "\033[34m"
    MAGENTA = "\033[35m"
    CYAN = "\033[36m"
    WHITE = "\033[37m"
    UNDERLINE = "\033[4m"
    RESET = "\033[0m"


def styled_print(
    *values: object,
    styles: list[str] | None = None,
    sep: str = " ",
    end: str | None = "\n",
    file: TextIO | None = None,
    flush: bool = False,
):
    style_prefix = "".join(styles) if styles else ""
    text = sep.join(map(str, values))
    print(f"{style_prefix}{text}{Style.RESET}", end=end, file=file, flush=flush)


if __name__ == "__main__":
    # 构建 M3U Manager
    build_m3u_manager()
    copy_files(
        ROOT_PATH / "M3U Manager.exe", ROOT_PATH / "Dopamine/Tools/M3U Manager.exe"
    )

    # 调用编译工具
    compile_project()

    # 将packager的编译结果复制到main下运行
    copy_files(bin_packager, bin_main)
    run_packager()  # *需要安装Wix Toolset v314
