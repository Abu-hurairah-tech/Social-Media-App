using CampusConnect.Api.Models;
using CampusConnect.Api.Security;

namespace CampusConnect.Api.Data;

public static class SeedDataFactory
{
    public static CampusDatabase Create(PasswordHasher passwordHasher)
    {
        var defaultPasswordHash = passwordHasher.Hash("Password123!");

        var comments = new List<CommentEntity>
        {
            new() { Id = "c1", PostId = "p1", AuthorId = "u2", Text = "Remarkable performance on the consensus benchmarks, Harry! How did you handle leader lease renewal under clock skew?", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u1", "u5" } }, CreatedAt = "2026-11-01T15:10:00Z" },
            new() { Id = "c2", PostId = "p1", AuthorId = "u1", Text = "@Elena We incorporated monotonic logical clocks and randomized election timeouts between 150-300ms.", ParentCommentId = "c1", ParentId = "c1", Reactions = new() { ["like"] = new() { "u2" } }, CreatedAt = "2026-11-01T15:35:00Z" },
            new() { Id = "c3", PostId = "p1", AuthorId = "u5", Text = "Great work. Did you test Byzantine fault scenarios or strictly crash-fault tolerance?", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u1" } }, CreatedAt = "2026-11-01T16:00:00Z" },
            new() { Id = "c4", PostId = "p2", AuthorId = "u1", Text = "A 4.2x speedup on 3D volumetric data is huge! Are you publishing code on the campus repository?", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u2" } }, CreatedAt = "2026-11-02T10:00:00Z" },
            new() { Id = "c5", PostId = "p2", AuthorId = "u2", Text = "@Harry Yes, will push to the AI Research Lab group repository by Friday with the TensorRT engine configs.", ParentCommentId = "c4", ParentId = "c4", Reactions = new() { ["like"] = new() { "u1" } }, CreatedAt = "2026-11-02T10:25:00Z" },
            new() { Id = "c6", PostId = "p3", AuthorId = "u1", Text = "Clean architecture! The PubSub decoupled state pattern makes future ASP.NET Core API integration seamless.", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u3" } }, CreatedAt = "2026-11-02T17:15:00Z" },
            new() { Id = "c7", PostId = "p3", AuthorId = "u3", Text = "Thanks Harry! Looking forward to wiring the real backend endpoints once our server repo is spun up.", ParentCommentId = "c6", ParentId = "c6", Reactions = new(), CreatedAt = "2026-11-02T17:40:00Z" },
            new() { Id = "c8", PostId = "p4", AuthorId = "u2", Text = "Nextflow containers are so clean for reproducibility. Would love to test our genomic transformer on this data.", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u4" } }, CreatedAt = "2026-11-03T12:00:00Z" },
            new() { Id = "c9", PostId = "p5", AuthorId = "u1", Text = "Proving forward secrecy mathematically is top tier. Let's do a joint seminar next Wednesday.", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u5" } }, CreatedAt = "2026-11-03T18:45:00Z" },
            new() { Id = "c10", PostId = "p5", AuthorId = "u5", Text = "@Harry Absolutely! I'll prepare the TLA+ specification slides.", ParentCommentId = "c9", ParentId = "c9", Reactions = new() { ["like"] = new() { "u1" } }, CreatedAt = "2026-11-03T19:05:00Z" },
            new() { Id = "c11", PostId = "p6", AuthorId = "u5", Text = "Compiling simulation kernels to Wasm is very clever for web accessibility.", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u1" } }, CreatedAt = "2026-11-04T09:10:00Z" },
            new() { Id = "c12", PostId = "p7", AuthorId = "u4", Text = "Saw it cruising outside the library! Loved the LED status screen.", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u3" } }, CreatedAt = "2026-11-04T12:30:00Z" },
            new() { Id = "c13", PostId = "p7", AuthorId = "u3", Text = "@Priya Thank you! Next up is multi-floor elevator signaling via Bluetooth.", ParentCommentId = "c12", ParentId = "c12", Reactions = new(), CreatedAt = "2026-11-04T12:45:00Z" },
            new() { Id = "c14", PostId = "p8", AuthorId = "u4", Text = "Downloading now! Perfect timing for our sensor sequence project.", ParentCommentId = null, ParentId = null, Reactions = new() { ["like"] = new() { "u2" } }, CreatedAt = "2026-11-04T15:40:00Z" }
        };

        List<CommentEntity> ForPost(string postId) =>
            comments.Where(c => c.PostId == postId).OrderBy(c => c.CreatedAt).ToList();

        return new CampusDatabase
        {
            Users = new List<UserEntity>
            {
                new()
                {
                    Id = "u1", Name = "Harry Thorne", Email = "harry@univ.edu", PasswordHash = defaultPasswordHash,
                    Headline = "CS Senior & Distributed Systems Enthusiast", Major = "Computer Science",
                    Department = "School of Computing", Semester = "Fall 2026", University = "Punjab University",
                    Year = "Senior", Bio = "Building fault-tolerant distributed systems and modern web applications. Teaching assistant for CS501. Passionate about consensus protocols, Go, and ASP.NET Core.",
                    Avatar = "assets/images/avatar-1.svg", CoverImage = "assets/images/cover-default.svg",
                    StudentId = "PU-2023-CS042", Gpa = "3.92", Location = "Campus Science Center, Lab 304",
                    Skills = new() { "Go", "C++", "Distributed Systems", "JavaScript", "ASP.NET Core", "Docker" },
                    Courses = new() { "CS501", "WT301", "PH510", "SEC550" }, Friends = new() { "u2", "u3", "u4" },
                    SavedPostIds = new() { "p2", "p5" },
                    OpenToOpportunities = true,
                    Role = "Admin",
                    IsVerifiedScholar = true,
                    EmailVerified = true,
                    SkillEndorsements = new()
                    {
                        ["Distributed Systems"] = new() { "u2", "u3", "u5" },
                        ["Go"] = new() { "u2", "u5" },
                        ["ASP.NET Core"] = new() { "u3", "u4" }
                    },
                    CreatedAt = "2024-09-01T08:00:00Z"
                },
                new()
                {
                    Id = "u2", Name = "Elena Rostova", Email = "elena@univ.edu", PasswordHash = defaultPasswordHash,
                    Headline = "AI & Multimodal Vision Research Fellow", Major = "Artificial Intelligence",
                    Department = "Data Science Institute", Semester = "Fall 2026", University = "Punjab University",
                    Year = "Graduate", Bio = "Focusing on 3D medical image segmentation and diffusion models for biomedical diagnostics. Research Fellow at the University ML Center.",
                    Avatar = "assets/images/avatar-2.svg", CoverImage = "assets/images/cover-default.svg",
                    StudentId = "PU-2022-AI018", Gpa = "4.00", Location = "Data Science Tower, Room 512",
                    Skills = new() { "PyTorch", "Python", "Computer Vision", "TensorRT", "CUDA", "LaTeX" },
                    Courses = new() { "AI602", "DS520", "MATH502" }, Friends = new() { "u1", "u3", "u5" },
                    OpenToOpportunities = true,
                    Role = "Faculty",
                    IsVerifiedScholar = true,
                    EmailVerified = true,
                    SkillEndorsements = new()
                    {
                        ["PyTorch"] = new() { "u1", "u4" },
                        ["Computer Vision"] = new() { "u1", "u3" },
                        ["TensorRT"] = new() { "u1" }
                    },
                    CreatedAt = "2024-09-01T09:00:00Z"
                },
                new()
                {
                    Id = "u3", Name = "Marcus Vance", Email = "marcus@univ.edu", PasswordHash = defaultPasswordHash,
                    Headline = "Software Engineering Sophomore & Web Dev", Major = "Software Engineering",
                    Department = "School of Computing", Semester = "Fall 2026", University = "Punjab University",
                    Year = "Sophomore", Bio = "Crafting lightweight, responsive user interfaces with zero framework overhead. Robotics hobbyist and ACM Web Master.",
                    Avatar = "assets/images/avatar-3.svg", CoverImage = "assets/images/cover-default.svg",
                    StudentId = "PU-2024-SE089", Gpa = "3.78", Location = "Founders Hall, East Wing",
                    Skills = new() { "JavaScript", "HTML5", "CSS3", "Node.js", "ROS 2", "C#" },
                    Courses = new() { "WT301", "ROB401", "CS201" }, Friends = new() { "u1", "u2", "u4" },
                    OpenToOpportunities = true,
                    Role = "Student",
                    IsVerifiedScholar = false,
                    EmailVerified = true,
                    SkillEndorsements = new()
                    {
                        ["JavaScript"] = new() { "u1", "u2" },
                        ["CSS3"] = new() { "u1" },
                        ["ROS 2"] = new() { "u4" }
                    },
                    CreatedAt = "2024-09-02T10:00:00Z"
                },
                new()
                {
                    Id = "u4", Name = "Priya Sharma", Email = "priya@univ.edu", PasswordHash = defaultPasswordHash,
                    Headline = "Bioinformatics Scholar & Computational Biologist", Major = "Bioinformatics",
                    Department = "Department of Biosciences", Semester = "Fall 2026", University = "Punjab University",
                    Year = "Junior", Bio = "Working on scalable genomic variant pipelines and molecular dynamics simulations on university clusters. President of Women in STEM.",
                    Avatar = "assets/images/avatar-4.svg", CoverImage = "assets/images/cover-default.svg",
                    StudentId = "PU-2023-BI031", Gpa = "3.88", Location = "Biotech Pavilion, Suite 102",
                    Skills = new() { "Python", "R", "Nextflow", "BLAST", "Statistical Genetics", "Linux" },
                    Courses = new() { "BIO420", "STAT401", "CS302" }, Friends = new() { "u1", "u3", "u5" },
                    OpenToOpportunities = true,
                    Role = "Student",
                    IsVerifiedScholar = false,
                    EmailVerified = true,
                    SkillEndorsements = new()
                    {
                        ["Nextflow"] = new() { "u2", "u5" },
                        ["Python"] = new() { "u1", "u2" }
                    },
                    CreatedAt = "2024-09-02T11:00:00Z"
                },
                new()
                {
                    Id = "u5", Name = "Liam Gallagher", Email = "liam@univ.edu", PasswordHash = defaultPasswordHash,
                    Headline = "Cybersecurity Analyst & Protocol Engineer", Major = "Cybersecurity",
                    Department = "Information Assurance", Semester = "Fall 2026", University = "Punjab University",
                    Year = "Graduate", Bio = "Auditing cryptographic primitives and network protocols. Active bug bounty hunter and competitive CTF captain.",
                    Avatar = "assets/images/avatar-5.svg", CoverImage = "assets/images/cover-default.svg",
                    StudentId = "PU-2022-CY009", Gpa = "3.95", Location = "Cyber Defense Lab, Basement Level",
                    Skills = new() { "Rust", "Network Protocols", "Formal Verification", "Wireshark", "Reverse Engineering" },
                    Courses = new() { "SEC550", "CS501", "NET410" }, Friends = new() { "u2", "u4" },
                    OpenToOpportunities = true,
                    Role = "Student",
                    IsVerifiedScholar = true,
                    EmailVerified = true,
                    SkillEndorsements = new()
                    {
                        ["Formal Verification"] = new() { "u1", "u2" },
                        ["Rust"] = new() { "u1" }
                    },
                    CreatedAt = "2024-09-03T12:00:00Z"
                }
            },
            Posts = new List<PostEntity>
            {
                new()
                {
                    Id = "p1", AuthorId = "u1", Title = "Distributed Raft Consensus Engine Implementation", CourseCode = "CS501",
                    Tags = new() { "#CS501", "#DistributedSystems", "#GoLang", "#FinalProject" },
                    Content = "Excited to share our completed term project for Advanced Distributed Systems! We designed a fault-tolerant Raft cluster with leader election, log replication, and snapshotting. Handled network partitions with zero split-brain.",
                    Media = "assets/images/project-1.svg",
                    CodeSnippet = "func (rf *Raft) startElection(term uint64) {\n    rf.mu.Lock()\n    rf.currentTerm, rf.votedFor = term, rf.me\n    rf.state = Candidate\n    args := RequestVoteArgs{Term: term, CandidateID: rf.me}\n    rf.mu.Unlock()\n    // Broadcast RequestVote RPCs to quorum peers\n    go rf.broadcastVotes(args, len(rf.peers)/2+1)\n}",
                    Reactions = new() { ["like"] = new() { "u2", "u3" }, ["heart"] = new() { "u2" }, ["celebrate"] = new() { "u4" }, ["idea"] = new() { "u5" }, ["thinking"] = new() },
                    CommentsCount = 3, SharesCount = 5, Comments = ForPost("p1"), CreatedAt = "2026-11-01T14:30:00Z"
                },
                new()
                {
                    Id = "p2", AuthorId = "u2", Title = "Medical Image Segmentation with U-Net & TensorRT", CourseCode = "AI602",
                    Tags = new() { "#MachineLearning", "#AI602", "#ComputerVision", "#Thesis" },
                    Content = "Our team finished training the enhanced 3D U-Net for brain lesion MRI segmentation. Achieved 0.912 Dice coefficient with a 4.2x inference speedup using NVIDIA TensorRT FP16 quantization.",
                    Media = "assets/images/project-2.svg",
                    Reactions = new() { ["like"] = new() { "u1", "u4" }, ["heart"] = new() { "u4" }, ["celebrate"] = new() { "u1", "u3", "u5" }, ["idea"] = new() { "u3" }, ["thinking"] = new() { "u5" } },
                    CommentsCount = 2, SharesCount = 8, Comments = ForPost("p2"), CreatedAt = "2026-11-02T09:15:00Z"
                },
                new()
                {
                    Id = "p3", AuthorId = "u3", Title = "Zero-Dependency Reactive UI Engine for Web Tech", CourseCode = "WT301",
                    Tags = new() { "#WebTech", "#VanillaJS", "#FrontendArchitecture", "#Coursework" },
                    Content = "Completed the Web Technologies milestone! Built an entire component-driven responsive dashboard using pure HTML5, CSS3 Custom Properties, and ES6 Modules without external framework overhead.",
                    Media = "",
                    CodeSnippet = "function createStore(initial) {\n  const listeners = new Map();\n  const subscribe = (topic, fn) => {\n    const set = listeners.get(topic) ?? new Set();\n    listeners.set(topic, set.add(fn));\n    return () => set.delete(fn);\n  };\n  const publish = (topic, payload) =>\n    listeners.get(topic)?.forEach((fn) => fn(payload));\n  return { state: initial, subscribe, publish };\n}",
                    Reactions = new() { ["like"] = new() { "u1", "u2", "u4" }, ["heart"] = new() { "u1" }, ["celebrate"] = new() { "u1" }, ["idea"] = new() { "u2" }, ["thinking"] = new() },
                    CommentsCount = 2, SharesCount = 2, Comments = ForPost("p3"), CreatedAt = "2026-11-02T16:45:00Z"
                },
                new()
                {
                    Id = "p4", AuthorId = "u4", Title = "High-Throughput Genomic Variant Caller in Nextflow", CourseCode = "BIO420",
                    Tags = new() { "#Bioinformatics", "#Genomics", "#Nextflow", "#Research" },
                    Content = "Pipeline deployed on the university HPC cluster. Scaled variant calling across 128 whole-exome sequencing samples in under 3 hours with automated quality metrics.",
                    Media = "",
                    CodeSnippet = "process CALL_VARIANTS_GATK {\n  tag \"$sample_id\"\n  cpus 8\n  memory '24 GB'\n  input:  tuple val(sample_id), path(bam), path(bai)\n  output: path(\"${sample_id}.filtered.vcf.gz\")\n  script:\n    \"gatk HaplotypeCaller -R ref.fa -I ${bam} -O ${sample_id}.vcf.gz\"\n}",
                    Reactions = new() { ["like"] = new() { "u2", "u5" }, ["heart"] = new() { "u3" }, ["celebrate"] = new() { "u2" }, ["idea"] = new() { "u1" }, ["thinking"] = new() },
                    CommentsCount = 1, SharesCount = 3, Comments = ForPost("p4"), CreatedAt = "2026-11-03T11:20:00Z"
                },
                new()
                {
                    Id = "p5", AuthorId = "u5", Title = "Formal Verification of Cryptographic Key Exchange Protocols", CourseCode = "SEC550",
                    Tags = new() { "#Cybersecurity", "#Cryptography", "#FormalVerification", "#Thesis" },
                    Content = "Verified nonces and session key forward secrecy against replay attacks using automated theorem provers. Manuscript preprint submitted to IEEE S&P.",
                    Media = "",
                    CodeSnippet = "pub fn verify_ephemeral_nonce(\n    transcript: &[u8; 32],\n    nonce: &[u8; 24],\n    seen: &mut HashSet<[u8; 24]>,\n) -> Result<SessionKey, ProtocolError> {\n    if !seen.insert(*nonce) {\n        return Err(ProtocolError::ReplayDetected);\n    }\n    Ok(kdf_derive_forward_secret(transcript, nonce))\n}",
                    Reactions = new() { ["like"] = new() { "u1", "u2" }, ["heart"] = new(), ["celebrate"] = new() { "u1" }, ["idea"] = new() { "u4" }, ["thinking"] = new() { "u3" } },
                    CommentsCount = 2, SharesCount = 4, Comments = ForPost("p5"), CreatedAt = "2026-11-03T18:00:00Z"
                },
                new()
                {
                    Id = "p6", AuthorId = "u1", Title = "Quantum Annealing Circuit Simulation Benchmarks", CourseCode = "PH510",
                    Tags = new() { "#QuantumComputing", "#Physics", "#PH510", "#Simulation" },
                    Content = "Simulating 24-qubit adiabatic Hamiltonian evolution compiled into WebAssembly. Memory footprint reduced by 60% compared to pure Python NumPy benchmarks.",
                    Media = "assets/images/project-3.svg",
                    Reactions = new() { ["like"] = new() { "u2", "u5" }, ["heart"] = new(), ["celebrate"] = new() { "u2" }, ["idea"] = new() { "u5" }, ["thinking"] = new() { "u4" } },
                    CommentsCount = 1, SharesCount = 6, Comments = ForPost("p6"), CreatedAt = "2026-11-04T08:30:00Z"
                },
                new()
                {
                    Id = "p7", AuthorId = "u3", Title = "Autonomous Campus Delivery Rover Prototype", CourseCode = "ROB401",
                    Tags = new() { "#Robotics", "#Hardware", "#IoT", "#ROB401" },
                    Content = "Field test successful! Rover navigated from the Student Union to the Engineering Library autonomously avoiding pedestrians via onboard 2D LiDAR.",
                    Media = "assets/images/project-4.svg",
                    Reactions = new() { ["like"] = new() { "u1", "u2", "u4", "u5" }, ["heart"] = new() { "u5" }, ["celebrate"] = new() { "u1", "u4" }, ["idea"] = new() { "u2" }, ["thinking"] = new() },
                    CommentsCount = 2, SharesCount = 7, Comments = ForPost("p7"), CreatedAt = "2026-11-04T12:00:00Z"
                },
                new()
                {
                    Id = "p8", AuthorId = "u2", Title = "Literature Review: Transformer Attention Mechanisms in Time-Series", CourseCode = "DS520",
                    Tags = new() { "#DataScience", "#Transformers", "#LiteratureReview", "#Research" },
                    Content = "Synthesized 45 recent papers on Informer, Autoformer, and PatchTST architectures for multi-variate sensor anomaly detection. Summary notes available for download.",
                    Media = "",
                    Reactions = new() { ["like"] = new() { "u1", "u3" }, ["heart"] = new() { "u4" }, ["celebrate"] = new(), ["idea"] = new() { "u1", "u4", "u5" }, ["thinking"] = new() },
                    CommentsCount = 1, SharesCount = 3, Comments = ForPost("p8"), CreatedAt = "2026-11-04T15:10:00Z"
                }
            },
            Comments = comments,
            FriendRequests = new List<FriendRequestEntity>
            {
                new() { Id = "fr1", SenderId = "u5", ReceiverId = "u1", Status = "pending", CreatedAt = "2026-11-04T10:00:00Z" },
                new() { Id = "fr2", SenderId = "u3", ReceiverId = "u5", Status = "pending", CreatedAt = "2026-11-04T11:30:00Z" }
            },
            Conversations = new List<ConversationEntity>
            {
                new() { Id = "room1", Type = "direct", Participants = new() { "u1", "u2" }, Name = "Elena Rostova", LastMessage = "I uploaded the revised TensorRT inference benchmark charts.", LastMessageSnippet = "I uploaded the revised TensorRT inference benchmark charts.", LastMessageTimestamp = "2026-11-04T16:20:00Z", UnreadCount = 1, UnreadByUser = new() { ["u1"] = 1, ["u2"] = 0 } },
                new() { Id = "room2", Type = "direct", Participants = new() { "u1", "u3" }, Name = "Marcus Vance", LastMessage = "Check out the mobile drawer animation on Safari!", LastMessageSnippet = "Check out the mobile drawer animation on Safari!", LastMessageTimestamp = "2026-11-04T15:45:00Z", UnreadCount = 0, UnreadByUser = new() { ["u1"] = 0, ["u3"] = 0 } },
                new() { Id = "room3", Type = "direct", Participants = new() { "u1", "u4" }, Name = "Priya Sharma", LastMessage = "Do you have the link to the bioinformatics cluster queue?", LastMessageSnippet = "Do you have the link to the bioinformatics cluster queue?", LastMessageTimestamp = "2026-11-04T13:10:00Z", UnreadCount = 0, UnreadByUser = new() { ["u1"] = 0, ["u4"] = 0 } }
            },
            Messages = new List<MessageEntity>
            {
                new() { Id = "m1", ConversationId = "room1", SenderId = "u2", Text = "Hey Harry! Did you check out the 3D U-Net post?", ReadBy = new() { "u2", "u1" }, Timestamp = "2026-11-04T16:00:00Z" },
                new() { Id = "m2", ConversationId = "room1", SenderId = "u1", Text = "Yes, incredible work Elena! 0.912 Dice score is state of the art.", ReadBy = new() { "u1", "u2" }, Timestamp = "2026-11-04T16:05:00Z" },
                new() { Id = "m3", ConversationId = "room1", SenderId = "u2", Text = "I uploaded the revised TensorRT inference benchmark charts.", ReadBy = new() { "u2" }, Timestamp = "2026-11-04T16:20:00Z" },
                new() { Id = "m4", ConversationId = "room2", SenderId = "u3", Text = "Hey Harry, how does the responsive grid handle smaller screens?", ReadBy = new() { "u3", "u1" }, Timestamp = "2026-11-04T15:30:00Z" },
                new() { Id = "m5", ConversationId = "room2", SenderId = "u1", Text = "It collapses the right sidebar at 1024px and uses the off-canvas drawer on mobile (<768px).", ReadBy = new() { "u1", "u3" }, Timestamp = "2026-11-04T15:40:00Z" },
                new() { Id = "m6", ConversationId = "room2", SenderId = "u3", Text = "Check out the mobile drawer animation on Safari!", ReadBy = new() { "u3", "u1" }, Timestamp = "2026-11-04T15:45:00Z" },
                new() { Id = "m7", ConversationId = "room3", SenderId = "u4", Text = "Do you have the link to the bioinformatics cluster queue?", ReadBy = new() { "u4", "u1" }, Timestamp = "2026-11-04T13:10:00Z" }
            },
            Groups = new List<GroupEntity>
            {
                new() { Id = "g1", Name = "Distributed Systems Study Group", Code = "CS-DIST-01", Category = "Academic", Description = "Deep dive into consensus algorithms, Byzantine fault tolerance, vector clocks, and actor frameworks.", Banner = "assets/images/project-1.svg", Members = new() { "u1", "u2", "u5" }, PostCount = 14, CreatorId = "u1", CreatedAt = "2024-09-10T00:00:00Z" },
                new() { Id = "g2", Name = "AI & Multimodal Vision Research Lab", Code = "AI-LAB-02", Category = "Research", Description = "Graduate and undergraduate research group exploring vision transformers, diffusion models, and edge inference.", Banner = "assets/images/project-2.svg", Members = new() { "u1", "u2", "u3", "u4" }, PostCount = 28, CreatorId = "u2", CreatedAt = "2024-09-12T00:00:00Z" },
                new() { Id = "g3", Name = "Web Engineering & UI/UX Cohort", Code = "WT-DEV-03", Category = "Coursework", Description = "Collaborative cohort for CS301 / WT301 students building responsive client-side web platforms.", Banner = "assets/images/cover-default.svg", Members = new() { "u1", "u3" }, PostCount = 9, CreatorId = "u3", CreatedAt = "2024-09-15T00:00:00Z" },
                new() { Id = "g4", Name = "Cybersecurity & CTF Defense Team", Code = "SEC-CTF-04", Category = "Club", Description = "Weekly reverse engineering, network forensics, web exploit analysis, and national CTF training.", Banner = "assets/images/project-3.svg", Members = new() { "u1", "u5" }, PostCount = 18, CreatorId = "u5", CreatedAt = "2024-09-18T00:00:00Z" }
            },
            Marketplace = new List<MarketplaceItemEntity>
            {
                new() { Id = "item1", Title = "Introduction to Algorithms (CLRS 4th Edition)", Category = "Textbooks", Price = 65.00, Condition = "Like New", CourseCode = "CS501", SellerId = "u1", SellerName = "Harry Thorne", Description = "Hardcover 4th Edition. Minimal highlighting in chapters 1-5, all algorithm pseudocode clean. Essential for CS501.", Image = "assets/images/project-1.svg", Status = "available", IsSold = false, CreatedAt = "2026-10-25T11:00:00Z" },
                new() { Id = "item2", Title = "NVIDIA Jetson Nano 4GB Developer Kit", Category = "Hardware", Price = 95.00, Condition = "Excellent", CourseCode = "ROB401", SellerId = "u3", SellerName = "Marcus Vance", Description = "Includes acrylic casing, 5V 4A power supply, and 64GB pre-flashed Ubuntu 20.04 micro-SD card. Ready for ROS 2 robotics projects.", Image = "assets/images/project-4.svg", Status = "available", IsSold = false, CreatedAt = "2026-10-28T14:30:00Z" },
                new() { Id = "item3", Title = "Deep Learning with PyTorch (Stevens, Antiga)", Category = "Textbooks", Price = 35.00, Condition = "Good", CourseCode = "AI602", SellerId = "u2", SellerName = "Elena Rostova", Description = "Paperback edition covering CNNs, RNNs, and deployment on edge devices. Includes supplementary Jupyter notebook annotations.", Image = "assets/images/project-2.svg", Status = "available", IsSold = false, CreatedAt = "2026-10-30T09:00:00Z" },
                new() { Id = "item4", Title = "Xilinx Artix-7 FPGA Development Board", Category = "Hardware", Price = 120.00, Condition = "Like New", CourseCode = "EE320", SellerId = "u5", SellerName = "Liam Gallagher", Description = "Artix-7 FPGA board with USB-JTAG programming cable. Used for Hardware Security & Cryptographic Verilog labs.", Image = "assets/images/project-3.svg", Status = "available", IsSold = false, CreatedAt = "2026-11-02T16:15:00Z" },
                new() { Id = "item5", Title = "Bioinformatics Pipeline & R Scripts Cheat Sheet", Category = "Notes", Price = 15.00, Condition = "Digital PDF", CourseCode = "BIO420", SellerId = "u4", SellerName = "Priya Sharma", Description = "Comprehensive 40-page indexed study guide and command reference for Bioconductor, DESeq2, and Nextflow workflows.", Image = "assets/images/cover-default.svg", Status = "available", IsSold = false, CreatedAt = "2026-11-03T10:45:00Z" }
            },
            AdCampaigns = new List<AdCampaignEntity>
            {
                new() { Id = "ad1", Title = "Fall 2026 Graduate Research Symposium", SponsorName = "University Dean of Research", Tagline = "Submit your coursework abstract by Nov 20th. Cash awards for top undergraduate & graduate oral presentations.", TargetAudience = "All Engineering & Sciences", Placement = "feed", BudgetTotal = 500.00, BudgetSpent = 215.50, Clicks = 412, Impressions = 3480, Status = "active", CtaText = "Submit Abstract", CtaLink = "#", Badge = "Official University Event", Image = "assets/images/cover-default.svg", CreatedAt = "2026-10-15T00:00:00Z" },
                new() { Id = "ad2", Title = "ACM Annual 48-Hour Campus Hackathon", SponsorName = "ACM Student Chapter & Google Cloud", Tagline = "Build AI-powered campus tools. Over $10,000 in prizes, mentorship, and free student cloud credits.", TargetAudience = "Computer Science & Engineering", Placement = "feed", BudgetTotal = 750.00, BudgetSpent = 480.00, Clicks = 890, Impressions = 7120, Status = "active", CtaText = "Register Free", CtaLink = "#", Badge = "Featured Hackathon", Image = "assets/images/project-1.svg", CreatedAt = "2026-10-20T00:00:00Z" },
                new() { Id = "ad3", Title = "University Textbook Buyback & Swap Initiative", SponsorName = "Campus Book Store", Tagline = "Trade your used STEM textbooks for campus dining dollars or immediate student store credit.", TargetAudience = "All Undergraduates", Placement = "feed", BudgetTotal = 300.00, BudgetSpent = 120.00, Clicks = 275, Impressions = 2190, Status = "active", CtaText = "View Exchange Rates", CtaLink = "#", Badge = "Campus Marketplace", Image = "assets/images/project-2.svg", CreatedAt = "2026-10-22T00:00:00Z" }
            },
            Orders = new List<OrderEntity>
            {
                new() { Id = "ord-1001", TransactionId = "TXN-SEED1001", UserId = "u1", ItemId = "item3", ItemIds = new() { "item3" }, ItemTitle = "Deep Learning with PyTorch (Stevens, Antiga)", Amount = 35.00, PaymentMethod = "Student Campus Card (Ending 4042)", DeliveryType = "Campus Pickup (Science Center)", Status = "Completed", CreatedAt = "2026-10-31T14:20:00Z" }
            },
            Notifications = new List<NotificationEntity>
            {
                new() { Id = "n1", UserId = "u1", ActorId = "u5", ActorName = "Liam Gallagher", Type = "connection", Message = "sent you a connection request.", Link = "pages/friends.html", IsRead = false, CreatedAt = "2026-11-04T10:00:00Z" },
                new() { Id = "n2", UserId = "u1", ActorId = "u2", ActorName = "Elena Rostova", Type = "endorsement", Message = "endorsed your skill Distributed Systems.", Link = "pages/profile.html", IsRead = false, CreatedAt = "2026-11-04T14:15:00Z" },
                new() { Id = "n3", UserId = "u1", ActorId = "u3", ActorName = "Marcus Vance", Type = "comment", Message = "commented on your post: Distributed Raft Consensus Engine Implementation.", Link = "index.html", IsRead = false, CreatedAt = "2026-11-04T15:30:00Z" },
                new() { Id = "n4", UserId = "u1", ActorId = "u4", ActorName = "Priya Sharma", Type = "reaction", Message = "celebrated your coursework showcase.", Link = "index.html", IsRead = true, CreatedAt = "2026-11-03T18:05:00Z" }
            },
            Opportunities = new List<OpportunityEntity>
            {
                new()
                {
                    Id = "opp1",
                    Title = "Undergraduate Research Assistant — Distributed Consensus",
                    Organization = "Punjab Systems Lab",
                    Type = "Research",
                    Location = "Campus Science Center (Hybrid)",
                    Stipend = "$22/hr • 12 hrs/wk",
                    Description = "Collaborate with doctoral researchers on Byzantine fault-tolerant state machine replication benchmarks in Go and Rust.",
                    Deadline = "2026-11-28",
                    RequiredSkills = new() { "Go", "Distributed Systems", "C++" },
                    PostedById = "u1",
                    PostedByName = "Harry Thorne",
                    ApplicantIds = new() { "u5" },
                    CreatedAt = "2026-11-01T12:00:00Z"
                },
                new()
                {
                    Id = "opp2",
                    Title = "ML Vision Engineering Intern (Spring 2027)",
                    Organization = "Data Science Institute",
                    Type = "Internship",
                    Location = "Data Science Tower • On-site",
                    Stipend = "$28/hr • Paid Internship",
                    Description = "Optimize 3D medical segmentation pipelines with TensorRT quantization and benchmark latency on edge GPUs.",
                    Deadline = "2026-12-05",
                    RequiredSkills = new() { "PyTorch", "Python", "Computer Vision" },
                    PostedById = "u2",
                    PostedByName = "Elena Rostova",
                    ApplicantIds = new() { "u3" },
                    CreatedAt = "2026-11-02T14:00:00Z"
                },
                new()
                {
                    Id = "opp3",
                    Title = "CS-501 Teaching Fellow — Spring Cohort",
                    Organization = "School of Computing",
                    Type = "TA",
                    Location = "Founders Hall & Remote Office Hours",
                    Stipend = "Tuition Credit + $1,800",
                    Description = "Lead weekly lab sessions, review distributed systems architecture submissions, and mentor senior capstone teams.",
                    Deadline = "2026-12-10",
                    RequiredSkills = new() { "ASP.NET Core", "Distributed Systems", "JavaScript" },
                    PostedById = "u3",
                    PostedByName = "Marcus Vance",
                    ApplicantIds = new(),
                    CreatedAt = "2026-11-03T09:30:00Z"
                },
                new()
                {
                    Id = "opp4",
                    Title = "Campus Security Auditing Fellowship",
                    Organization = "Cyber Defense Lab",
                    Type = "Fellowship",
                    Location = "Remote / Lab Hours",
                    Stipend = "$2,500 Grant",
                    Description = "Audit student-built web APIs, verify OAuth/JWT flows, and co-author the Fall 2026 security posture whitepaper.",
                    Deadline = "2026-12-18",
                    RequiredSkills = new() { "Rust", "Network Protocols", "Formal Verification" },
                    PostedById = "u5",
                    PostedByName = "Liam Gallagher",
                    ApplicantIds = new() { "u4" },
                    CreatedAt = "2026-11-04T11:00:00Z"
                }
            },
            Sessions = new List<UserSessionEntity>(),
            SecurityAuditLogs = new List<SecurityAuditEntity>(),
            Reports = new List<ContentReportEntity>(),
            UploadedFiles = new List<UploadedFileEntity>(),
            LastUpdated = DateTime.UtcNow.ToString("O")
        };
    }
}
