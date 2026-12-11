using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using RcloneFileWatcherCore.DTO;
using RcloneFileWatcherCore.Enums;
using RcloneFileWatcherCore.Infrastructure.Logging.Interfaces;
using RcloneFileWatcherCore.Logic.Services;
using RcloneFileWatcherCore.Logic.Interfaces;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;

namespace RcloneFileWatcherCore.Tests.Services
{
    [TestClass]
    public class FilePrepareServiceTests
    {
        private Mock<ILogger> _loggerMock;
        private Mock<IFileSystem> _fileSystemMock;
        private ConcurrentDictionary<string, FileDTO> _fileList;
        private List<PathDTO> _syncPathDTO;
        private FilePrepareService _service;

        [TestInitialize]
        public void Setup()
        {
            _loggerMock = new Mock<ILogger>();
            _fileSystemMock = new Mock<IFileSystem>();
            _fileList = new ConcurrentDictionary<string, FileDTO>();
            _syncPathDTO = new List<PathDTO>
            {
                new PathDTO
                {
                    WatchingPath = "d:\\TestPath",
                    RcloneFilesFromPath = "d:\\files-from-test.txt",
                    RcloneBatch = "d:\\rclone_test.bat",
                    ExcludeContains = new List<string> { ".tmp", ".temp" }
                }
            };

            _service = new FilePrepareService(_loggerMock.Object, _syncPathDTO, _fileList, _fileSystemMock.Object);
        }

        [TestMethod]
        public void IsFileFiltered_WhenFileExistsAndIsNotDirectory_ReturnsFalse()
        {
            // Arrange
            var fileDto = new FileDTO
            {
                FullPath = "d:\\TestPath\\test.txt",
                NotifyFilters = NotifyFilters.FileName,
                WatcherChangeTypes = WatcherChangeTypes.Created
            };

            _fileSystemMock.Setup(x => x.FileExists(fileDto.FullPath)).Returns(true);
            _fileSystemMock.Setup(x => x.DirectoryExists(fileDto.FullPath)).Returns(false);

            // Act & Assert
            Assert.IsFalse(_service.IsFileFiltered(fileDto, new List<string>()));
        }

        [TestMethod]
        public void IsFileFiltered_WhenFileIsExcluded_ReturnsTrue()
        {
            // Arrange
            var fileDto = new FileDTO
            {
                FullPath = "d:\\TestPath\\test.tmp",
                NotifyFilters = NotifyFilters.FileName,
                WatcherChangeTypes = WatcherChangeTypes.Created
            };

            _fileSystemMock.Setup(x => x.FileExists(fileDto.FullPath)).Returns(true);
            _fileSystemMock.Setup(x => x.DirectoryExists(fileDto.FullPath)).Returns(false);

            // Act & Assert
            Assert.IsTrue(_service.IsFileFiltered(fileDto, new List<string> { ".tmp" }));
        }

        [TestMethod]
        public void IsFileFiltered_WhenDeletedFileAndNotDirectory_ReturnsFalse()
        {
            // Arrange
            var fileDto = new FileDTO
            {
                FullPath = "d:\\TestPath\\deleted.txt",
                NotifyFilters = NotifyFilters.FileName,
                WatcherChangeTypes = WatcherChangeTypes.Deleted
            };

            _fileSystemMock.Setup(x => x.FileExists(fileDto.FullPath)).Returns(false);
            _fileSystemMock.Setup(x => x.DirectoryExists(fileDto.FullPath)).Returns(false);

            // Act & Assert
            Assert.IsFalse(_service.IsFileFiltered(fileDto, new List<string>()));
        }

        [TestMethod]
        public void IsFileFiltered_WhenDirectoryAndCreated_ReturnsFalse()
        {
            // Arrange
            var fileDto = new FileDTO
            {
                FullPath = "d:\\TestPath\\NewDirectory",
                NotifyFilters = NotifyFilters.DirectoryName,
                WatcherChangeTypes = WatcherChangeTypes.Created
            };

            _fileSystemMock.Setup(x => x.FileExists(fileDto.FullPath)).Returns(false);
            _fileSystemMock.Setup(x => x.DirectoryExists(fileDto.FullPath)).Returns(true);

            // Act & Assert
            Assert.IsFalse(_service.IsFileFiltered(fileDto, new List<string>()));
        }

        [TestMethod]
        public void IsFileFiltered_WhenDirectoryDeletedAndNotExists_ReturnsFalse()
        {
            // Arrange
            var fileDto = new FileDTO
            {
                FullPath = "d:\\TestPath\\DeletedDirectory",
                NotifyFilters = NotifyFilters.DirectoryName,
                WatcherChangeTypes = WatcherChangeTypes.Deleted
            };

            _fileSystemMock.Setup(x => x.FileExists(fileDto.FullPath)).Returns(false);
            _fileSystemMock.Setup(x => x.DirectoryExists(fileDto.FullPath)).Returns(false);

            // Act & Assert
            Assert.IsFalse(_service.IsFileFiltered(fileDto, new List<string>()));
        }

        [TestMethod]
        public void PrepareFilesToSync_WhenNoPathFound_ReturnsNull()
        {
            // Arrange
            var sourcePath = "d:\\NonExistentPath";

            // Act
            var result = _service.PrepareFilesToSync(sourcePath, 0);

            // Assert
            Assert.IsNull(result);
            _loggerMock.Verify(x => x.Log(LogLevel.Error, It.IsAny<string>(), null), Times.Once);
        }

        [TestMethod]
        public void EscapeGlob_EscapesRcloneFilterMetacharacters()
        {
            Assert.AreEqual(@"Report \[final\].pdf", FilePrepareService.EscapeGlob("Report [final].pdf"));
            Assert.AreEqual(@"a\{1,2\}\*\?.txt", FilePrepareService.EscapeGlob("a{1,2}*?.txt"));
            Assert.AreEqual(@"back\\slash", FilePrepareService.EscapeGlob(@"back\slash"));
            Assert.AreEqual("plain/sub dir/file.txt", FilePrepareService.EscapeGlob("plain/sub dir/file.txt"));
        }

        [TestMethod]
        public void EscapeGlob_EscapesALeadingCommentMarker()
        {
            // rclone skips lines starting with # or ; in an --include-from file.
            Assert.AreEqual(@"\#notes.txt", FilePrepareService.EscapeGlob("#notes.txt"));
            Assert.AreEqual(@"\;draft.txt", FilePrepareService.EscapeGlob(";draft.txt"));
            Assert.AreEqual("dir/#notes.txt", FilePrepareService.EscapeGlob("dir/#notes.txt"));
        }

        [TestMethod]
        public void PrepareFilesToSync_EscapesFileNames_ButKeepsTheDirectoryWildcard()
        {
            _fileSystemMock.Setup(x => x.FileExists("d:\\TestPath\\Report [final].pdf")).Returns(true);
            _fileSystemMock.Setup(x => x.DirectoryExists("d:\\TestPath\\New [dir]")).Returns(true);
            _fileList["file"] = new FileDTO
            {
                SourcePath = "d:\\TestPath",
                PathPreparedToSync = "Report [final].pdf",
                FullPath = "d:\\TestPath\\Report [final].pdf",
                NotifyFilters = NotifyFilters.FileName | NotifyFilters.LastWrite,
                WatcherChangeTypes = WatcherChangeTypes.Changed
            };
            _fileList["dir"] = new FileDTO
            {
                SourcePath = "d:\\TestPath",
                PathPreparedToSync = "New [dir]/**",
                FullPath = "d:\\TestPath\\New [dir]",
                NotifyFilters = NotifyFilters.DirectoryName,
                WatcherChangeTypes = WatcherChangeTypes.Created
            };

            var result = _service.PrepareFilesToSync("d:\\TestPath", 0, long.MaxValue, out var taken);

            CollectionAssert.AreEquivalent(new List<string> { @"Report \[final\].pdf", @"New \[dir\]/**" }, result);
            Assert.AreEqual(2, taken.Count);
            Assert.AreEqual(0, _fileList.Count);
        }

        [TestMethod]
        public void PrepareFilesToSync_LeavesChangesThatAreWaitingForARetry()
        {
            _fileSystemMock.Setup(x => x.FileExists(It.IsAny<string>())).Returns(true);
            FileDTO Change(string name, long nextAttempt) => new FileDTO
            {
                SourcePath = "d:\\TestPath",
                PathPreparedToSync = name,
                FullPath = "d:\\TestPath\\" + name,
                NotifyFilters = NotifyFilters.FileName | NotifyFilters.LastWrite,
                WatcherChangeTypes = WatcherChangeTypes.Changed,
                NextAttemptUtcTicks = nextAttempt
            };
            _fileList["due"] = Change("due.txt", nextAttempt: 100);
            _fileList["waiting"] = Change("waiting.txt", nextAttempt: 101);

            var result = _service.PrepareFilesToSync("d:\\TestPath", 0, nowUtcTicks: 100, out var taken);

            CollectionAssert.AreEquivalent(new List<string> { "due.txt" }, result);
            Assert.AreEqual(1, taken.Count);
            Assert.IsTrue(_fileList.ContainsKey("waiting"), "A change whose retry time has not come stays queued.");
            Assert.IsFalse(_fileList.ContainsKey("due"));
        }

        [TestMethod]
        public void FolderExclusion_AlsoCoversTheEventForTheFolderItself()
        {
            var sep = Path.DirectorySeparatorChar;
            var exclusions = new List<string> { $"{sep}target{sep}" };
            FileDTO Dir(string path, WatcherChangeTypes change) => new FileDTO
            {
                FullPath = path,
                NotifyFilters = NotifyFilters.DirectoryName,
                WatcherChangeTypes = change
            };
            var project = $"{sep}srv{sep}Repos{sep}Rust{sep}RustCommander";
            _fileSystemMock.Setup(x => x.DirectoryExists(It.IsAny<string>())).Returns(false);

            // "cargo clean" deletes target/ itself: without the trailing separator the event's path
            // (".../target") does not contain "/target/", and "target/**" would reach rclone.
            Assert.IsTrue(_service.IsFileFiltered(Dir($"{project}{sep}target", WatcherChangeTypes.Deleted), exclusions));
            Assert.IsTrue(_service.IsFileFiltered(Dir($"{project}{sep}target{sep}release{sep}build{sep}parking", WatcherChangeTypes.Deleted), exclusions));
            // A folder that only starts with the same letters is not excluded.
            Assert.IsFalse(_service.IsFileFiltered(Dir($"{project}{sep}targets", WatcherChangeTypes.Deleted), exclusions));
        }

        [TestMethod]
        public void ExclusionWrittenWithForwardSlashes_MatchesOnEveryPlatform()
        {
            // The docs recommend "/target/"; on Windows the event paths use backslashes.
            var sep = Path.DirectorySeparatorChar;
            var dir = new FileDTO
            {
                FullPath = $"{sep}srv{sep}Rust{sep}App{sep}target{sep}release",
                NotifyFilters = NotifyFilters.DirectoryName,
                WatcherChangeTypes = WatcherChangeTypes.Deleted
            };
            _fileSystemMock.Setup(x => x.DirectoryExists(It.IsAny<string>())).Returns(false);

            Assert.IsTrue(_service.IsFileFiltered(dir, new List<string> { "/target/" }));
        }

        [TestMethod]
        public void EmptyExclusionEntry_DoesNotExcludeEverything()
        {
            var file = new FileDTO
            {
                FullPath = "d:\\TestPath\\keep.txt",
                NotifyFilters = NotifyFilters.FileName | NotifyFilters.LastWrite,
                WatcherChangeTypes = WatcherChangeTypes.Changed
            };
            _fileSystemMock.Setup(x => x.FileExists(file.FullPath)).Returns(true);

            Assert.IsFalse(_service.IsFileFiltered(file, new List<string> { "", ".tmp" }));
        }

        [TestMethod]
        public void FolderExclusion_DoesNotMatchAFileOfThatName()
        {
            var sep = Path.DirectorySeparatorChar;
            var file = new FileDTO
            {
                FullPath = $"{sep}srv{sep}notes{sep}target",
                NotifyFilters = NotifyFilters.FileName | NotifyFilters.LastWrite,
                WatcherChangeTypes = WatcherChangeTypes.Changed
            };
            _fileSystemMock.Setup(x => x.FileExists(file.FullPath)).Returns(true);

            Assert.IsFalse(_service.IsFileFiltered(file, new List<string> { $"{sep}target{sep}" }));
        }

        [TestMethod]
        public void CollapseDirectoryRules_DropsEntriesUnderADirectoryRule()
        {
            var input = new List<string> { "a/**", "a/f1.txt", "a/sub/f2.txt", "b/f3.txt" };

            var result = FilePrepareService.CollapseDirectoryRules(input);

            CollectionAssert.AreEquivalent(new List<string> { "a/**", "b/f3.txt" }, result);
        }

        [TestMethod]
        public void CollapseDirectoryRules_DropsNestedRuleCoveredByAShorterOne()
        {
            var input = new List<string> { "a/**", "a/sub/**", "a/sub/x.txt" };

            var result = FilePrepareService.CollapseDirectoryRules(input);

            CollectionAssert.AreEquivalent(new List<string> { "a/**" }, result);
        }

        [TestMethod]
        public void CollapseDirectoryRules_NoDirectoryRules_ReturnsUnchanged()
        {
            var input = new List<string> { "a/f1.txt", "b/c/f2.txt" };

            var result = FilePrepareService.CollapseDirectoryRules(input);

            CollectionAssert.AreEquivalent(input, result);
        }
    }
}