import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DataService, Skill, TechTag } from '../../../shared/services/data.service';

@Component({
  selector: 'app-admin-skills',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './admin-skills.component.html',
  styleUrls: ['../admin.component.css']
})
export class AdminSkillsComponent implements OnInit {
  skills: Skill[] = [];
  selectedSkill: Skill | null = null;
  isNew = false;

  // Tech tags (chip list)
  techTags: TechTag[] = [];
  newTagName = '';
  isAddingTag = false;

  notice = '';
  isError = false;

  // Drag & Drop state
  dragIndex: number | null = null;
  dragOverIndex: number | null = null;
  isSavingOrder = false;

  constructor(private dataService: DataService) {}

  ngOnInit() {
    this.loadSkills();
    this.loadTechTags();
  }

  private showNotice(msg: string, error = false) {
    this.notice = msg;
    this.isError = error;
    setTimeout(() => {
      if (this.notice === msg) this.notice = '';
    }, 3000);
  }

  async loadSkills() {
    this.skills = await this.dataService.getRawSkills();
  }

  async loadTechTags() {
    this.techTags = await this.dataService.getRawTechTags();
  }

  selectSkill(skill: Skill) {
    this.selectedSkill = { ...skill };
    this.isNew = false;
  }

  createNew() {
    this.selectedSkill = {
      id: 0,
      name: '',
      percentage: 80
    };
    this.isNew = true;
  }

  cancelEdit() {
    this.selectedSkill = null;
  }

  async saveSkill() {
    if (!this.selectedSkill) return;
    if (!this.selectedSkill.name.trim()) {
      this.showNotice('Yetenek adı boş olamaz.', true);
      return;
    }

    const success = await this.dataService.saveRawSkill(this.selectedSkill, this.isNew);
    if (success) {
      this.selectedSkill = null;
      await this.loadSkills();
      this.showNotice('Yetenek kaydedildi.');
    } else {
      this.showNotice('Yetenek kaydedilirken bir hata oluştu.', true);
    }
  }

  async deleteSkill(id: number) {
    if (confirm('Bu yeteneği silmek istediğinize emin misiniz?')) {
      const success = await this.dataService.deleteRawSkill(id);
      if (success) {
        if (this.selectedSkill?.id === id) {
          this.selectedSkill = null;
        }
        await this.loadSkills();
        this.showNotice('Yetenek silindi.');
      } else {
        this.showNotice('Yetenek silinirken bir hata oluştu.', true);
      }
    }
  }

  async addTechTag() {
    const trimmed = this.newTagName.trim();
    if (!trimmed || this.isAddingTag) return;

    this.isAddingTag = true;
    const success = await this.dataService.saveRawTechTag({ id: 0, name: trimmed }, true);
    this.isAddingTag = false;

    if (success) {
      this.newTagName = '';
      await this.loadTechTags();
      this.showNotice('Teknoloji etiketi eklendi.');
    } else {
      this.showNotice('Etiket eklenirken bir hata oluştu.', true);
    }
  }

  async deleteTechTag(id: number) {
    const success = await this.dataService.deleteRawTechTag(id);
    if (success) {
      await this.loadTechTags();
      this.showNotice('Etiket kaldırıldı.');
    } else {
      this.showNotice('Etiket kaldırılırken hata oluştu.', true);
    }
  }

  // ── Drag & Drop Handlers ──────────────────────────────────────

  onDragStart(index: number) {
    this.dragIndex = index;
  }

  onDragOver(event: DragEvent, index: number) {
    event.preventDefault();
    this.dragOverIndex = index;
  }

  onDragLeave() {
    this.dragOverIndex = null;
  }

  async onDrop(event: DragEvent, dropIndex: number) {
    event.preventDefault();
    if (this.dragIndex === null || this.dragIndex === dropIndex) {
      this.dragIndex = null;
      this.dragOverIndex = null;
      return;
    }

    const moved = this.skills.splice(this.dragIndex, 1)[0];
    this.skills.splice(dropIndex, 0, moved);

    this.dragIndex = null;
    this.dragOverIndex = null;

    await this.saveOrder();
  }

  onDragEnd() {
    this.dragIndex = null;
    this.dragOverIndex = null;
  }

  async saveOrder() {
    this.isSavingOrder = true;
    const items = this.skills.map((s, i) => ({ id: s.id, orderIndex: i }));
    await this.dataService.reorderSkills(items);
    this.isSavingOrder = false;
  }
}
