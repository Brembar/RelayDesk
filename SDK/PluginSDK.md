# RelayDesk 2.0 extension SDK

Build a reusable form in a UTF-8 JSON file. Forms create local drafts for agents or cards on the project board. They can only read what the person using the form types into the fields. They have no runtime hooks, code execution, network requests or automatic sends.

## Try the example

1. Open **Mission Control → Community → Extensions → Import JSON**. Select **release-note.json** from this folder.
2. Inspect the complete definition before choosing **Add to project**. Check the author independently. Display names and version numbers are self-reported.
3. Choose **Open form** and enter a title and answers. Choose **Review result**. You can edit the assembled text or cancel.
4. Save the draft and review the chosen agent and model before sending. Board outputs open the new card's board. No model request happens during installation or form completion.
5. To remove a form, choose **Inspect → Remove**. Existing tasks remain.

## Format

Use the exact case shown in the sample. All properties except Multiline are required. Unknown properties are rejected. The file limit is 64 KB.

| Property | Meaning |
| --- | --- |
| Format | Use `RelayDesk.Extension.1`. |
| Id | Unique per project. Start with a lowercase English letter and use 2–60 lowercase letters, digits, hyphens or dots. The two built-in IDs are reserved. |
| Name | Display title up to 60 characters. |
| Author | Display credit up to 50 characters. |
| Version | Three groups of digits separated by dots, up to 32 characters. This is a label. Any replacement of an existing ID needs explicit review. |
| Description | Purpose of the form, up to 400 characters. |
| Output | `Draft`, `Task`, `Bug`, `Research`, `Decision` or `Milestone`. All except Draft create a Backlog card. |
| Fields | One to eight input definitions in display order. |
| Template | Plain text with named slots, up to 6,000 characters before expansion. |

Each field has a unique **Key** starting with a lowercase English letter and containing up to 32 lowercase letters, digits or underscores. The **Label** is a single line up to 80 characters. Set **Multiline** to true for up to 4,000 characters of input. The default is a single line of up to 500 characters.

Use each field at least once as `{{key}}`. Every slot needs a matching input. Repeated references are allowed. Substitution happens once, so a value containing another slot stays literal. All answers are required. The expanded result must fit 8,000 characters.

Use **Get example** to save a second definition and change its ID before importing your own variation. Use only synthetic examples in shared extension files. An agent will see the generated text if a user later submits the draft.
