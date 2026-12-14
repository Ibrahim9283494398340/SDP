# SDP

ASP.NET Core MVC app (OxuMen) for student reading assessments.

## Database

Data is stored in SQLite through Entity Framework Core.

- Database file: `src/OxuMen/App_Data/oxumen.db` (created automatically on first run)
- Connection string: `ConnectionStrings:OxuMen` in `appsettings.json`
- Tables: `Students`, `GroupTasks`, `GroupTaskStudents`, `ReadingAssessments`

### Moving old JSON data

If `App_Data` still contains `students.json`, `group-tasks.json` or
`assessments.json` from the earlier version, they are imported into the
database on startup and renamed to `*.json.imported`.

## Sign-in and roles

Every page needs a signed-in user. There are four roles:

| Role    | Can see and do |
|---------|----------------|
| Admin   | Manages teachers on the **Teachers** page: creates them, chooses which classes each one has, removes them. Sees every student on the **Students** page and can move a student to another class there. The admin cannot change a teacher's password; teachers change their own under **Change Password**. Can also see and work in every class. |
| Teacher | Only **their own classes** (chosen by the admin): those groups, their students, tasks and results, and the same through `/api`. Other classes do not appear in lists or drop-downs, and opening one directly shows *Access Denied* or *Not Found*. A teacher with no classes sees nothing. Can reset the password of a student in their classes. |
| Student | Only **My Page** (`/My`): their own profile, the tasks assigned to them and their own results. Teacher notes are not shown. Also shows their **parent code**. |
| Parent  | Only **their own children** (`/Parent`): each child's tasks, results and the teacher's notes. Can message the teachers of a child's class under **Messages**. |

Accounts live in the `Users` table (passwords are PBKDF2-hashed) and
teachers' classes in `TeacherClasses`, parent links in `ParentChildren`,
parent codes in `ParentCodes` and parent–teacher messages in `Messages`. On a database created before these
existed, the tables are added on startup; existing data is kept.

### Example accounts

On startup:

- If there is no admin, one is created from `Seed:AdminUserName` /
  `Seed:AdminPassword`. If the password is empty, a random one is printed
  **once** in the console log.
- If `Seed:TeacherPassword` is set, an example teacher is created from
  `Seed:TeacherUserName`, and if it has no classes it gets
  `Seed:TeacherClasses`.

`appsettings.Development.json` sets these for local development:

| User name | Password     | Role                    |
|-----------|--------------|-------------------------|
| `admin`   | `admin123`   | Admin                   |
| `teacher` | `teacher123` | Teacher of classes 1A and 1B |
| `student` | `student123` | Student "Example Student" in 1A, with one sample result and teacher note |
| `parent`  | `parent123`  | Parent of "Example Student" |

These passwords are in the repository, so change them before the site is
used for real. The development settings are not used in production, where
the admin password should be set without a file, for example:

```
dotnet user-secrets init
dotnet user-secrets set "Seed:AdminPassword" "a-strong-password"
```

or with the environment variable `Seed__AdminPassword`.

### Parent accounts

Each student has a **parent code** (like `K7Q4-2MXA`), shown on the
student's *My Page* and on the teacher's student page. On the sign-in page a
parent chooses **Create a parent account** and enters the code; the new
account is linked to that child. A parent can add more children with their
codes on *My Children*. Without a code nobody can link to a child.

### Messages

A parent opens a child and chooses **Message Teacher** next to one of the
teachers of the child's class. A teacher can also start from a student's
page with **Message** next to a linked parent. Both see their conversations
under **Messages**, with the number of unread ones in the menu. Sending
needs the current links (the parent linked to the child, the teacher having
the child's class); older conversations stay readable after a change.

### Student accounts

Students create their own account: on the sign-in page they choose
**Create your account** and enter their name, class, a user name and a
password. This makes a new student profile in that class and signs them in.
Only student accounts can be created this way; teacher accounts are added
by a teacher under **Add Teacher**.

If a student forgets their password, a teacher opens the student and
chooses **Reset Password**. Resetting a password, or a student changing
their own, signs that account out everywhere else. Deleting a student also
deletes their account.

## Sign in with Google

The sign-in page shows **Sign in with Google** once a Google client ID and
secret are set (otherwise the button is hidden).

- A Google account that is **linked** to an OxuMen account signs straight in.
- The first time, a **student** makes their account there (name, class,
  user name; no password needed). A **parent** does the same with their
  child's parent code.
- **Teachers, admins** and anyone who already has an account sign in with
  their password once, then open **Google hesabı** at the top of the page
  and press **Link Google account**. Teacher accounts are still only made
  by the admin.
- Accounts are matched by Google's permanent account ID, not the e-mail
  address. Links are kept in the `ExternalLogins` table (added on startup).
- Someone who signed up with Google has no password; they can set one under
  **Şifrəni dəyiş**, and only then remove the Google link.

### Setting it up

1. In the Google Cloud Console, open *APIs & Services → OAuth consent
   screen* and set up the app (External, with your e-mail as a test user
   while testing).
2. Under *Credentials*, create an **OAuth client ID** of type *Web
   application* and add these **Authorized redirect URIs**:
   - `http://localhost:5123/signin-google`
   - `https://localhost:7270/signin-google`
   - `https://<your-site>/signin-google` for the real site
3. Give the app the ID and secret (not in a file in the repository):

```
cd src/OxuMen
dotnet user-secrets set "Authentication:Google:ClientId" "....apps.googleusercontent.com"
dotnet user-secrets set "Authentication:Google:ClientSecret" "GOCSPX-..."
```

or use the environment variables `Authentication__Google__ClientId` and
`Authentication__Google__ClientSecret`.

Children's personal Google accounts (Family Link) and school Google
accounts may only be allowed to sign in to other apps if a parent or the
school's Google admin allows it.

## Speech-to-text for reading (Gemini)

On **Record Results** (open a task, then a student) a teacher can record
the child reading aloud, or choose a recording made elsewhere (for example
on a phone), and press **Transcribe and fill in**:

1. The recording goes to the server, which sends it to the Gemini API
   (`gemini-3.5-transcribe`, **verbatim** mode, Azerbaijani `az-AZ`) and
   deletes the uploaded file at Google afterwards. Nothing is stored in
   our database.
2. The transcript is shown. If the teacher pasted the **passage text**,
   the spoken words are lined up with the passage: *Total Words Read* is
   how far the child got, *Correct Words Read* how many of those passage
   words were read right, and missed or wrong words are shown in red.
   Repeats and self-corrections are not counted as errors.
3. *Duration* is the length of the recording. The teacher checks the
   numbers (and trims the duration if the recording started early) and
   saves as before.

### Setting it up

Get an API key from Google AI Studio and give it to the app without
putting it in a file in the repository:

```
cd src/OxuMen
dotnet user-secrets set "Gemini:ApiKey" "your-key"
```

or set the environment variable `Gemini__ApiKey`. Without a key the
button shows "Speech-to-text is not set up yet".

Other settings in the `Gemini` section of `appsettings.json`:

| Setting        | Default                 | Meaning |
|----------------|-------------------------|---------|
| `Model`        | `gemini-3.5-transcribe` | Any Gemini model that takes audio. A general model (e.g. `gemini-3.5-flash`) is asked for a verbatim transcript with a prompt instead. |
| `LanguageCode` | `az-AZ`                 | Language the children read in; empty = detect automatically. |

Each teacher can transcribe up to 20 recordings a minute.

The browser only allows the microphone on `https://` addresses and on
`localhost`.

**Before real use with children:** the Gemini API's additional terms say
it must not be used in a site that is directed at, or likely to be used
by, people under 18. Students sign in to OxuMen, so check this with the
team or supervisor (Gemini through Google Cloud's Vertex AI is under
different terms). Also, on the free tier Google may use what it receives
to improve its products; a billed project does not. These are recordings
of children's voices, so the school's consent rules apply too.

## Run

```
cd src/OxuMen
dotnet restore
dotnet run
```
